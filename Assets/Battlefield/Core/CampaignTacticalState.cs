using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class CheckpointOptionalAttribute : Attribute { }

    public enum TacticalLoss { None, CriticalDestroyed, CrewKilled, Ammunition, Crash }

    public struct CampaignUnitCondition
    {
        public int Armor, Structure, Engine, FireControl, Movement, Weapon, Motive;
        public int Ground, Jump, Swim, JumpTmm, WeaponHitsBeforeEngine;
        public bool HasMobility;

        public UnitReadout Readout(UnitProfile profile) => new(profile, profile.Armor - Armor, profile.Structure - Structure,
            HeatStage.Cool, Engine, FireControl, Movement, Weapon);
    }

    public struct CampaignBattleModifiers
    {
        public bool ExposedInWoods, OpposingCriticalReroll, OpposingInitiativeReroll;
        public int OpposingInitiativeBonus;
    }

    public readonly struct CampaignWeather
    {
        public readonly BattlefieldTemperature Temperature;
        public readonly BattlefieldAtmosphere Atmosphere;
        public readonly decimal Gravity;

        public CampaignWeather(BattlefieldTemperature temperature, BattlefieldAtmosphere atmosphere, decimal gravity) =>
            (Temperature, Atmosphere, Gravity) = (temperature, atmosphere, gravity);

        public BattlefieldEnvironment Create(bool enabled = true, bool fire = true) =>
            new(enabled, temperature: Temperature, atmosphere: Atmosphere, gravity: Gravity > 0 ? Gravity : 1, fireRules: fire);
    }

    public sealed partial class BattleTurn
    {
        [CheckpointOptional] private CampaignBattleModifiers campaignModifiers;
        [CheckpointOptional] private bool campaignCriticalSpent, campaignInitiativeSpent;
        [CheckpointOptional] private CampaignEdgeTrack campaignEdge;
        [CheckpointOptional] private int campaignEdgeOpportunity;
        [CheckpointOptional] private int campaignEndEdgeSlot;
        [CheckpointOptional] private HashSet<UnitState> edgeObservers;
        [CheckpointOptional] private Dictionary<(UnitState Unit, MovementMode Mode, CampaignEdgeUse Use), bool> movementEdge;
        [CheckpointOptional] private MovementMode edgeMovementMode;
        [CheckpointOptional] private int edgeFacingIndex;

        internal void InstallCampaignEdge(CampaignEdgeTrack edge) => campaignEdge = edge?.Copy();
        public int CampaignEdgeRemaining(UnitState unit) => unit?.Pilot is { } pilot ? campaignEdge?.Remaining(pilot.Id) ?? 0 : 0;
        internal bool CanUseCampaignEdge(UnitState unit, CampaignEdgeUse use) =>
            unit?.Pilot is { } pilot && campaignEdge?.Available(pilot.Id, use) == true;

        public bool AutomatesCampaignEdge(UnitState unit) => unit?.Pilot is { } pilot && campaignEdge?.AutoEnabled(pilot.Id) == true;

        public bool RequestMovementEdge(UnitState unit, MovementMode mode)
        {
            if (campaignEdge == null || PendingCombatReaction != null || !CanMove(unit) || FollowingDismount == unit ||
                mode is not (MovementMode.Ground or MovementMode.Sprint) || roster.MovementReason(unit, mode) != null) return false;
            if (Offer(CampaignEdgeUse.SpeedDemon, CombatReactionKind.EdgeSpeedDemon, 1, mode == MovementMode.Sprint ? "+4 inches" : "+2 inches")) return true;
            return Offer(CampaignEdgeUse.Nimble, CombatReactionKind.EdgeNimble, NimbleCost(unit),
                "+1 TMM and permission to cross enemy hexes. Landing on occupied hexes remains prohibited.");

            bool Offer(CampaignEdgeUse use, CombatReactionKind kind, int cost, string description)
            {
                if (!CanUseCampaignEdge(unit, use) || CampaignEdgeRemaining(unit) < cost ||
                    movementEdge?.ContainsKey((unit, mode, use)) == true ||
                    movementEdge?.GetValueOrDefault((unit, mode == MovementMode.Ground ? MovementMode.Sprint : MovementMode.Ground, use)) == true)
                    return false;
                edgeMovementMode = mode;
                PendingCombatReaction = new CombatReaction(kind, unit, new AttackDeclaration(null, unit),
                    CampaignEdgeRemaining(unit), criticalRoll: $"{mode}: {description}", edgeCost: cost);
                return true;
            }
        }

        // Sprint uses the same TMM as Ground in Alpha Strike.
        private static int NimbleCost(UnitState unit) => unit.GroundTmm >= 3 ? 2 : 1;

        private bool RespondMovementEdge(CombatReaction prompt, int choice)
        {
            var unit = prompt.Unit;
            if (!CanMove(unit) || choice != 0 && choice != prompt.EdgeCost) return false;
            var use = prompt.Kind == CombatReactionKind.EdgeNimble ? CampaignEdgeUse.Nimble : CampaignEdgeUse.SpeedDemon;
            if (choice != 0 && !UseCampaignEdge(unit, use, new CampaignEdgeFacts
            {
                Window = CampaignEdgeWindow.Movement, Ground = edgeMovementMode == MovementMode.Ground,
                Sprint = edgeMovementMode == MovementMode.Sprint, SprintedTmm = unit.GroundTmm
            }, out _)) return false;
            movementEdge ??= new Dictionary<(UnitState, MovementMode, CampaignEdgeUse), bool>();
            movementEdge[(unit, edgeMovementMode, use)] = choice != 0;
            if (choice != 0) roster.InvalidateMovementPlans();
            PendingCombatReaction = null;
            RequestMovementEdge(unit, edgeMovementMode);
            return true;
        }

        internal bool UsesNimble(UnitState unit, MovementMode mode) =>
            movementEdge?.GetValueOrDefault((unit, mode, CampaignEdgeUse.Nimble)) == true;

        internal int EdgeMoveBonus(UnitState unit, MovementMode mode) =>
            movementEdge?.GetValueOrDefault((unit, mode, CampaignEdgeUse.SpeedDemon)) == true
                ? mode == MovementMode.Sprint ? 4 : 2 : 0;

        private void RequestCautious()
        {
            if (campaignEdge == null) return;
            while (edgeFacingIndex < roster.AllUnits.Count)
            {
                var unit = roster.AllUnits[edgeFacingIndex++];
                if (!roster.Owns(unit) || !unit.Definition.Profile.HasFacing || unit.IsDestroyed ||
                    !CanUseCampaignEdge(unit, CampaignEdgeUse.Cautious)) continue;
                var enemy = roster.Units.Where(other => unit.Team != other.Team && !other.IsDestroyed &&
                    CombatGeometry.Trace(roster.Map, unit.Position, other.Position, attackerProfile: unit.Definition.Profile,
                        targetProfile: other.Definition.Profile, attackerAltitude: CombatGeometry.SightAltitude(roster.Map, unit),
                        targetAltitude: CombatGeometry.SightAltitude(roster.Map, other)).BlockedBy == null)
                    .OrderBy(other => unit.Position.Distance(other.Position)).FirstOrDefault();
                int automatic = (int)unit.Facing;
                if (enemy != null)
                    automatic = Enumerable.Range(0, 6).OrderBy(direction =>
                        unit.Position.Neighbor((HexDirection)direction).Distance(enemy.Position))
                        .ThenBy(direction => direction == (int)unit.Facing ? 0 : 1).First();
                PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeCautious, unit, new AttackDeclaration(null, unit),
                    CampaignEdgeRemaining(unit), criticalRoll: "Change facing at the start of Combat.", automaticFacing: automatic);
                return;
            }
        }

        private bool RespondCautious(CombatReaction prompt, int choice, int direction)
        {
            var unit = prompt.Unit;
            if (Phase != TurnPhase.Combat || !roster.Owns(unit) || choice is < 0 or > 1 ||
                choice != 0 && ((uint)direction >= 6 || (HexDirection)direction == unit.Facing)) return false;
            if (choice != 0)
            {
                if (!UseCampaignEdge(unit, CampaignEdgeUse.Cautious, new CampaignEdgeFacts { Window = CampaignEdgeWindow.CombatStart },
                    out _)) return false;
                unit.Face((HexDirection)direction);
                Log($"{BattleDamage.Name(unit)} faces {unit.Facing} before Combat declarations.");
            }
            PendingCombatReaction = null;
            RequestCautious();
            return true;
        }

        private bool RequestCoolantFlush()
        {
            if (campaignEdge == null) return false;
            while (campaignEndEdgeSlot < roster.AllUnits.Count)
            {
                var unit = roster.AllUnits[campaignEndEdgeSlot++];
                if (!CanChooseEndOption(unit) || !unit.TracksHeat || unit.Readout.Heat == HeatStage.Cool ||
                    !CanUseCampaignEdge(unit, CampaignEdgeUse.CoolantFlush)) continue;
                int available = Math.Min(2, Math.Min(CampaignEdgeRemaining(unit), (int)unit.Readout.Heat));
                PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeCoolant, unit, new AttackDeclaration(null, unit),
                    available, criticalRoll: $"Current heat {(int)unit.Readout.Heat}");
                return true;
            }
            return false;
        }

        private bool RespondCoolant(CombatReaction prompt, int choice)
        {
            if (choice < 0 || choice > prompt.Available || !CanChooseEndOption(prompt.Unit)) return false;
            var unit = prompt.Unit;
            var before = unit.Readout;
            if (choice != 0)
            {
                if (!UseCampaignEdge(unit, CampaignEdgeUse.CoolantFlush,
                    new CampaignEdgeFacts { Window = CampaignEdgeWindow.EndPhase, Heat = (int)before.Heat, Requested = choice }, out var effect)) return false;
                unit.UpdateReadout(before.Armor, before.Structure, (HeatStage)((int)before.Heat - effect.HeatReduction));
                Log($"{BattleDamage.Name(unit)} Coolant Flush: {(int)before.Heat} → {(int)unit.Readout.Heat} heat.");
            }
            PendingCombatReaction = null;
            return true;
        }

        private bool UseCampaignEdge(UnitState unit, CampaignEdgeUse use, CampaignEdgeFacts facts, out CampaignEdgeEffect effect)
        {
            effect = default;
            if (!CanUseCampaignEdge(unit, use) || !campaignEdge.TryApply(unit.Pilot.Id, $"battle/{++campaignEdgeOpportunity}", use, facts, out effect)) return false;
            Log($"{BattleDamage.Name(unit)} spends {effect.Tokens} Edge · {use}. {CampaignEdgeRemaining(unit)} left.");
            return true;
        }

        internal void InstallCampaignModifiers(CampaignBattleModifiers modifiers) => campaignModifiers = modifiers;
        internal int CampaignInitiativeBonus(Team side) => side == Team.Enemy ? campaignModifiers.OpposingInitiativeBonus : 0;
        internal bool CampaignWoodsExposed(UnitState unit) => campaignModifiers.ExposedInWoods && unit?.Team == Team.Allied;

        internal bool UseCampaignCriticalReroll(UnitState target)
        {
            if (target.Team != Team.Allied || !campaignModifiers.OpposingCriticalReroll || campaignCriticalSpent) return false;
            campaignCriticalSpent = true;
            Log("Command complication: the opposing force rerolls the critical result.");
            return true;
        }

        private void CampaignInitiativeReaction(int modifier)
        {
            if (!campaignModifiers.OpposingInitiativeReroll || campaignInitiativeSpent || Number != 1 || EnemyRoll >= AlliedRoll) return;
            campaignInitiativeSpent = true;
            int first = D6(), second = D6();
            EnemyRoll = first + second + modifier;
            Log($"Command complication: opposing initiative reroll {first}+{second} ({modifier:+0;-0;0}) = {EnemyRoll}.");
        }
    }
}
