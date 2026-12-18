using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    [Flags]
    public enum OptionalBattleRules
    {
        None = 0,
        HitTheDeck = 1,
        DiggingIn = 2,
        ExpandedRanges = 4,
        Minefields = 8,
        HullDown = 16,
        PlantedFields = 32,
        ExtremeDepth = 64,
        PavedBonus = 128,
        DeliberateHeat = 256,
        ActiveStealth = 512,
        PointDefense = 1024,
        AdvancedTerrain = 2048,
        Skidding = 4096,
        ForcedWithdrawal = 8192,
        Morale = 16384,
        SpecialCommand = 32768,
        All = HitTheDeck | DiggingIn | ExpandedRanges | Minefields | HullDown | PlantedFields | ExtremeDepth |
            PavedBonus | DeliberateHeat | ActiveStealth | PointDefense | AdvancedTerrain | Skidding | ForcedWithdrawal | Morale | SpecialCommand
    }

    public sealed partial class BattleTurn
    {
        private readonly HashSet<UnitState> enteredExtremeDepth = new();

        internal void RecordExtremeDepth(MovementPlan plan)
        {
            if (!roster.Map.HasRule(OptionalBattleRules.ExtremeDepth) || plan.IsFlight) return;
            int start = plan.Mode == MovementMode.Jump ? plan.LockedBridge.Count - 1 : 0;
            for (int i = start; i < plan.LockedBridge.Count; i++)
            {
                var step = plan.LockedBridge[i];
                var tile = roster.Map[step.Hex];
                int depth = plan.IsSwimming && step.Altitude is { } level ? tile.WaterSurface - level :
                    !step.Altitude.HasValue ? GroundMovement.WaterDepth(tile, plan.Unit.Definition.Profile) : 0;
                if (depth >= 11) enteredExtremeDepth.Add(plan.Unit);
            }
        }

        private void ResolveExtremeDepth()
        {
            if (!roster.Map.HasRule(OptionalBattleRules.ExtremeDepth)) return;
            var tested = new HashSet<UnitState>();
            foreach (var unit in roster.Units)
            {
                if (unit.Carrier != null || unit.IsDestroyed || unit.Definition.Profile == null ||
                    !enteredExtremeDepth.Contains(unit) && unit.WaterDepthOn(roster.Map[unit.Position]) < 11) continue;
                Log(null, detail: $"{BattleDamage.Name(unit)} entered or remained at depth 11 inches or more: immediate pressure check before Combat.");
                tested.Add(unit);
                immediateStructuralDamage.RecordDepthPressure(unit);
            }
            enteredExtremeDepth.Clear();
            if (tested.Count == 0) return;
            FlushStructuralEffects();
            attacks.RemoveAll(order => tested.Contains(order.Attacker) && order.Attacker.IsDestroyed ||
                order.Target != null && tested.Contains(order.Target) && order.Target.IsDestroyed);
        }

        public bool CanPrepareInfantry(UnitState unit, OptionalBattleRules action)
        {
            if (action is not (OptionalBattleRules.HitTheDeck or OptionalBattleRules.DiggingIn) ||
                !roster.Map.HasRule(action) || !CanMove(unit) || unit.Withdrawing || unit == FollowingDismount ||
                !unit.CanAttack || unit.Airborne || unit.Definition.Profile is not { } profile)
                return false;
            if (action == OptionalBattleRules.HitTheDeck) return profile.IsInfantry && !unit.HitTheDeck;
            var tile = roster.Map[unit.Position];
            bool canDig = profile.Kind == UnitKind.ConventionalInfantry &&
                profile.Motive is (GroundMotive.Foot or GroundMotive.Motorized) && !profile.HasAnyAbility("MEC", "XMEC") &&
                tile.TerrainId is not ("paved" or "road");
            return (canDig || profile.HasAbility("TRN")) && tile.BuildingHeight == 0 &&
                tile.TerrainId != "water" && !unit.OnBridgeDeck && !roster.Map.FieldworkAt(unit.Position);
        }

        public bool PrepareInfantry(UnitState unit, OptionalBattleRules action)
        {
            if (!CanPrepareInfantry(unit, action)) return false;
            unit.DiggingIn = action == OptionalBattleRules.DiggingIn;
            unit.HitTheDeck = !unit.DiggingIn;
            string name = BattleDamage.Name(unit);
            Log(unit.DiggingIn ? $"{name} starts digging in." : $"{name} hits the deck.",
                detail: unit.DiggingIn
                    ? "Movement and attacks spent. Fieldworks are ready in the End Phase if the unit survives."
                    : "Movement spent. TMM 0, incoming attacks +1 TN, outgoing Anti-Mech +1 TN.");
            return roster.Hold(unit);
        }

        internal void ResolveHullDown(MovementPlan plan)
        {
            var unit = plan.Unit;
            if (plan.LeavesHullDown)
            {
                unit.HullDown = false;
                Log(null, detail: $"{BattleDamage.Name(unit)} spends {unit.HullDownMovementCost} inches leaving hull down.");
            }
            if (unit.IsDestroyed || plan.HullDownAttempts == 0) return;
            int number = 7;
            var map = roster.Map;
            var tile = map[unit.Position];
            bool shelter = map.FieldworkAt(unit.Position) || GroundMovement.TryCost(new Tile("clear", tile.Elevation), tile, unit.Definition.Profile, out int travel) && travel > 2;
            for (int side = 0; side < 6 && !shelter; side++)
            {
                var adjacent = unit.Position.Neighbor((HexDirection)side);
                shelter = map.Contains(adjacent) && map[adjacent].Elevation != tile.Elevation;
            }
            for (int i = 0; i < plan.HullDownAttempts; i++)
            {
                int first = CombatD6(), second = CombatD6();
                unit.HullDown = first + second >= number - (shelter ? 2 : 0);
                Log(unit.HullDown ? $"{BattleDamage.Name(unit)} goes hull down." : null,
                    detail: $"Hull down attempt {i + 1}: spent {unit.HullDownMovementCost} inches; " +
                    $"{first}+{second} vs {number} − {(shelter ? 2 : 0)} terrain = {number - (shelter ? 2 : 0)}; " +
                    (unit.HullDown ? "success." : "failed."));
                if (unit.HullDown) break;
            }
        }

        private void FinishFieldworks()
        {
            foreach (var unit in roster.Units)
            {
                if (!unit.DiggingIn) continue;
                unit.DiggingIn = false;
                if (unit.IsDestroyed || unit.Carrier != null) continue;
                roster.Map.CompleteFieldwork(unit.Position);
                Log($"{BattleDamage.Name(unit)} finishes digging in at {unit.Position.ToOffset()}.",
                    detail: "Infantry using this hex have TMM 0 and +2 TN against incoming attacks.");
            }
        }
    }
}
