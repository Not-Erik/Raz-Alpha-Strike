using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        public event Action<UnitState> UnitDrifted;
        private readonly HashSet<UnitState> rapidTravel = new();
        private bool AdvancedTerrainEnabled => roster.Map.HasRule(OptionalBattleRules.AdvancedTerrain);

        private void StartTerrainTurn()
        {
            rapidTravel.Clear();
            if (!AdvancedTerrainEnabled) return;
            foreach (var unit in roster.Units)
            {
                unit.MagmaExposure = false;
                unit.MaySink = false;
                if (roster.Map[unit.Position].TerrainId == "quicksand" && !unit.Airborne && !unit.OnBridgeDeck)
                    unit.Bogged = true;
                if (!unit.Airborne && !unit.OnBridgeDeck && unit.Carrier == null &&
                    roster.Map[unit.Position].TerrainId == "magma-liquid")
                    ApplyLiquidMagma(unit, cost: 0);
            }
            FinishTerrainMovement();
        }

        internal void ResolveTerrainMovement(MovementPlan plan, ref HexDirection facing)
        {
            var unit = plan.Unit;
            var profile = unit.Definition.Profile;
            if (profile == null || !AdvancedTerrainEnabled && !roster.Map.HasRule(OptionalBattleRules.Skidding)) return;
            var map = roster.Map;
            bool jump = plan.Mode == MovementMode.Jump;
            bool flight = plan.IsFlight;
            bool testedSkid = false, originBog = AdvancedTerrainEnabled && NeedsBog(unit, map[unit.Position]);
            if (originBog && !jump && !flight && !CheckBog(unit, unit.Position, escaping: unit.Bogged))
            {
                plan.InterruptForTerrain(0);
                return;
            }
            if (jump && unit.Bogged) { unit.Bogged = false; unit.QuicksandDepth = 0; }
            int iceInches = 0, prefixCost = 0;
            int first = jump || flight ? plan.LockedPath.Count - 1 : 1;
            for (int i = first; i < plan.LockedPath.Count && i > 0; i++)
            {
                var point = plan.LockedPath[i];
                var previous = plan.LockedPath[i - 1];
                var tile = map[point];
                bool deck = !flight && !plan.IsSwimming && plan.LockedBridge[i].Altitude is { } level && map.LiveBridgeAt(point, level) != null;
                if (flight && plan.FlightDestination?.Altitude.HasValue != false) break;
                if (!deck && tile.TerrainId is ("ice" or "thin-ice")) iceInches += 2;
                int cost = 2;
                if (!jump && !flight && !deck && !plan.IsSwimming &&
                    GroundMovement.TryUnitCost(map[previous], tile, unit, out int groundCost)) cost = groundCost;
                prefixCost += cost;
                bool paved = deck || tile.TerrainId is "paved" or "road";
                bool testSkid = plan.Mode == MovementMode.Sprint && (paved || iceInches > 0) ||
                    !flight && (jump && iceInches > 0 || iceInches * 2 > unit.GroundMove);
                if (!testedSkid && testSkid && EligibleTraction(unit) && roster.Map.HasRule(OptionalBattleRules.Skidding))
                {
                    testedSkid = true;
                    int tmm = jump ? unit.JumpTmm : unit.GroundTmm;
                    int a = CombatD6(), b = CombatD6(), number = profile.Skill + tmm;
                    Log($"{BattleDamage.Name(unit)} skid check: {a}+{b} vs {number}.",
                        detail: $"Skill {profile.Skill} + TMM {tmm} = {number}. {(a + b >= number ? "Controlled." : "Skids.")}");
                    if (a + b < number)
                    {
                        facing = ResolveSkid(plan, i, jump ? plan.LockedCost : prefixCost);
                        return;
                    }
                }
                if (!AdvancedTerrainEnabled || deck || plan.IsSwimming) continue;
                if (tile.RapidsFlow.HasValue) rapidTravel.Add(unit);
                if (jump || flight) cost = 0;
                if (CheckGroundFailure(unit, point, jump, flight, cost) ||
                    (NeedsBog(unit, map[point], landing: flight) || flight && map[point].TerrainId is ("swamp" or "quicksand")) && !CheckBog(unit, point, escaping: false, landed: flight))
                {
                    plan.InterruptForTerrain(i, spentBeforeHazard: jump || flight ? plan.LockedCost : prefixCost);
                    return;
                }
            }
        }

        private static bool EligibleTraction(UnitState unit) => unit.Definition.Profile is { } profile &&
            (profile.IsMech || profile.Motive is GroundMotive.Tracked or GroundMotive.Wheeled);

        private static bool NeedsBog(UnitState unit, Tile tile, bool landing = false)
        {
            var profile = unit.Definition.Profile;
            if (profile == null || !landing && (unit.OnBridgeDeck || unit.Airborne) || profile.Motive == GroundMotive.Hover) return false;
            return tile.TerrainId switch
            {
                "snow" or "mud" or "swamp" or "quicksand" or "tundra" or "magma-crust" or "magma-liquid" => true,
                "sand" => profile.Motive == GroundMotive.Wheeled && !profile.HasAbility("DUN"),
                _ => false
            };
        }

        private bool CheckBog(UnitState unit, Hex point, bool escaping, bool landed = false)
        {
            var map = roster.Map;
            var tile = map[point];
            var profile = unit.Definition.Profile;
            bool automatic = !escaping && (tile.TerrainId == "quicksand" || landed && tile.TerrainId == "swamp");
            int terrain = tile.TerrainId is "tundra" or "magma-crust" or "snow" or "mud" ? 1 : 0;
            int stance = profile.HasAnyAbility("QUAD", "TRIPOD") ? -1 : 0;
            int number = profile.Skill + terrain + stance;
            int a = automatic ? 0 : CombatD6(), b = automatic ? 0 : CombatD6();
            bool passed = !automatic && a + b >= number;
            unit.Bogged = !passed;
            if (passed) unit.QuicksandDepth = 0;
            else if (escaping && tile.TerrainId == "quicksand") unit.MaySink = true;
            Log($"{BattleDamage.Name(unit)} {(passed ? escaping ? "escapes bog" : "passes bog check" : "bogs down")} at {point.ToOffset()}.",
                detail: automatic ? "Landing in swamp or entering quicksand causes automatic bogging." :
                    $"Bog {(escaping ? "escape" : "crossing")}: Skill {profile.Skill}, terrain {terrain:+0;-0;0}, chassis {stance:+0;-0;0}. {a}+{b} vs TN {number}.");
            if (!passed && !escaping && tile.TerrainId == "swamp")
            {
                int first = CombatD6(), second = CombatD6();
                Log(null, detail: $"Swamp conversion: {first}+{second} vs 12 at {point.ToOffset()}.");
                if (first + second == 12)
                    map.ChangeTerrain(point, new Tile("quicksand", tile.Elevation));
            }
            return passed;
        }

        private bool CheckGroundFailure(UnitState unit, Hex point, bool jump, bool landed, int cost)
        {
            var map = roster.Map;
            var tile = map[point];
            if (tile.TerrainId == "magma-liquid") return ApplyLiquidMagma(unit, cost);
            if (tile.TerrainId is not ("thin-ice" or "magma-crust") || !EligibleTraction(unit) && !landed) return false;
            int die = CombatD6(), modifier = jump && tile.TerrainId == "magma-crust" ? 2 : 0;
            Log(null, detail: $"{tile.TerrainId} at {point.ToOffset()}: d6 {die} {modifier:+0;-0;0} vs 6.");
            if (die + modifier < 6) return false;
            if (tile.TerrainId == "thin-ice")
            {
                var water = new Tile("water", tile.Elevation - tile.IceDepth, waterSurface: tile.Elevation);
                map.ChangeTerrain(point, water);
                Log($"Ice breaks under {BattleDamage.Name(unit)} at {point.ToOffset()}.");
                if (!GroundMovement.CanOccupy(water, unit.Definition.Profile)) immediateStructuralDamage.QueueStructuralDestruction(unit);
                else immediateStructuralDamage.RecordHazard(unit, 1, tile.IceDepth);
                return true;
            }
            map.ChangeTerrain(point, new Tile("magma-liquid", tile.Elevation));
            Log($"Magma crust breaks under {BattleDamage.Name(unit)} at {point.ToOffset()}.");
            ApplyLiquidMagma(unit, cost);
            return true;
        }

        private bool ApplyLiquidMagma(UnitState unit, int cost)
        {
            var profile = unit.Definition.Profile;
            bool vulnerable = profile.Kind != UnitKind.BattleMech &&
                (profile.Kind != UnitKind.IndustrialMech || !profile.HasAbility("SEAL") || unit.Readout.Armor == 0);
            if (vulnerable)
            {
                immediateStructuralDamage.QueueStructuralDestruction(unit);
                Log($"{BattleDamage.Name(unit)} is lost in liquid magma.");
                return true;
            }
            unit.MagmaExposure = true;
            if (unit.Readout.Armor == 0)
            {
                int points = 1 + cost / 2;
                immediateStructuralDamage.RecordHazard(unit, points);
                Log(null, detail: $"Liquid magma: no armor, 1 base + {cost}/2 → {points} damage.");
            }
            return unit.Lethal;
        }

        private HexDirection ResolveSkid(MovementPlan plan, int index, int prefixCost)
        {
            var map = roster.Map;
            var unit = plan.Unit;
            var profile = unit.Definition.Profile;
            var point = plan.LockedPath[index];
            int initialLevel = plan.LockedBridge[index].Altitude ?? GroundMovement.Level(map[point], profile);
            int roll = CombatD6();
            var direction = (HexDirection)(((int)unit.Facing + roll - 1) % 6);
            int inches = (unit.GroundMove + 1) / 2;
            int traveled = 0;
            var steps = new List<FlightStep>();
            bool collision = false;
            int tmm = plan.Mode == MovementMode.Jump ? unit.JumpTmm : unit.GroundTmm;
            int impact = profile.Size + tmm / 2;
            for (int n = 0; n < inches / 2; n++)
            {
                var next = point.Neighbor(direction);
                if (!map.Contains(next)) break;
                var tile = map[next];
                var bridge = map.LiveBridgeAt(next, initialLevel);
                if (map.BuildingAt(next) is { Collapsed: false } building && bridge == null)
                {
                    DamageBuilding(building, impact, "skid collision", immediate: true);
                    collision = true;
                    break;
                }
                if (bridge == null && (tile.BuildingHeight > 0 || tile.TerrainId == "water" ||
                    GroundMovement.Level(tile, profile) != initialLevel || !GroundMovement.CanOccupy(tile, profile) ||
                    !map.HasBridgeClearance(next, initialLevel, profile.Height)))
                {
                    collision = true;
                    break;
                }
                if (roster.TryGet(next, out var target) && target != unit)
                {
                    int a = CombatD6(), b = CombatD6();
                    var sight = CombatGeometry.Trace(map, point, next, attackerProfile: profile,
                        targetProfile: target.Definition.Profile, attackerAltitude: initialLevel,
                        targetAltitude: CombatGeometry.SightAltitude(map, target),
                        attackerHullDown: unit.HullDown, targetHullDown: target.HullDown);
                    int targetTerm = CombatGeometry.ReadTargetFactors(target, CombatGeometry.RearBonus(target, point) > 0).Total;
                    int equipment = profile.FireControlPenalty, industrial = profile.HasAbility("I-TSM") ? 2 : 0;
                    int specialist = unit.HasSpa(PilotAbility.MeleeSpecialist) ? -1 : 0;
                    int dodge = target.HasSpa(PilotAbility.Dodge) ? 2 : 0, rider = target.ExternalPassenger != null ? 3 : 0;
                    var environment = Environment?.AttackModifiers(map, unit, point, next, weapon: false) ?? default;
                    int terrain = sight.VegetationModifier + sight.Fields + sight.Smoke + (sight.Cover ? 1 : 0) + (sight.Underwater ? 1 : 0);
                    int number = profile.Skill + targetTerm + equipment + industrial + specialist + dodge + rider + terrain + environment.Total + 1 + 2;
                    bool hit = a + b >= number;
                    Log(null, detail: $"Skid contact {BattleDamage.Name(target)}: Skill {profile.Skill}, target {targetTerm:+0;-0;0}, " +
                        $"equipment {equipment:+0;-0;0}, I-TSM {industrial:+0;-0;0}, Melee Specialist {specialist:+0;-0;0}, " +
                        $"Dodge {dodge:+0;-0;0}, rider {rider:+0;-0;0}, terrain {terrain:+0;-0;0}, environment {environment.Total:+0;-0;0}, " +
                        $"charge +1, unintentional +2. {a}+{b} vs {number}.");
                    if (hit)
                    {
                        if (target.Definition.Profile?.IsInfantry != true) immediateStructuralDamage.RecordHazard(target, impact);
                        collision = true;
                        break;
                    }
                    // Traversal is permitted on a miss. Occupied cells are never landing slots.
                    point = next;
                    traveled += 2;
                    continue;
                }
                point = next;
                traveled += 2;
                steps.Add(new FlightStep(next, bridge == null ? null : initialLevel));
            }
            if (collision) immediateStructuralDamage.RecordHazard(unit, profile.Size);
            int abrasion = traveled / 4;
            if (abrasion > 0) immediateStructuralDamage.RecordHazard(unit, abrasion, checkMotive: !collision);
            Log($"{BattleDamage.Name(unit)} skids {traveled}″ and stops{(collision ? " after a collision" : "")}.",
                detail: $"Direction d6 {roll} from {unit.Facing} → {direction}. Half MV {inches}″. " +
                    $"Abrasion {traveled}/4 → {abrasion}. Collision {(collision ? profile.Size : 0)} self damage.");
            plan.InterruptForTerrain(index, steps, prefixCost);
            return unit.Facing;
        }

        internal void ResolveTerrainHold(UnitState unit)
        {
            if (!AdvancedTerrainEnabled || unit == null || unit.Airborne || unit.OnBridgeDeck) return;
            var tile = roster.Map[unit.Position];
            if (NeedsBog(unit, tile)) CheckBog(unit, unit.Position, escaping: unit.Bogged);
            CheckGroundFailure(unit, unit.Position, jump: false, landed: false, cost: 0);
        }

        internal void FinishTerrainMovement() => FlushStructuralEffects();

        private void ResolveRapids()
        {
            if (!AdvancedTerrainEnabled) return;
            var map = roster.Map;
            foreach (var unit in roster.AllUnits)
            {
                var tile = map[unit.Position];
                if (unit.IsDestroyed || unit.Carrier != null || unit.Airborne || unit.OnBridgeDeck ||
                    unit.Definition.Profile?.Motive == GroundMotive.Hover || tile.RapidsFlow is not { } flow) continue;
                int a = CombatD6(), b = CombatD6(), number = unit.Definition.Profile.Skill + 2;
                var next = unit.Position.Neighbor(flow);
                bool moves = a + b < number && map.Contains(next) && !roster.TryGet(next, out _) &&
                    map[next].TerrainId == "water" && map.HasBridgeClearance(next, Math.Max(map[next].Elevation, unit.LevelOn(map[next])), unit.Definition.Profile.Height) &&
                    GroundMovement.CanOccupy(map[next], unit.Definition.Profile);
                Log($"{BattleDamage.Name(unit)} rapids: {a}+{b} vs {number}{(moves ? $" → {next.ToOffset()}" : " → stays")}.",
                    detail: $"Skill {unit.Definition.Profile.Skill} + 2. Flow {flow}. {(rapidTravel.Contains(unit) ? "Crossed rapids this turn." : "Still in rapids.")}");
                if (!moves) continue;
                roster.Drift(unit, next);
                if (map[next].WaterDepth >= 11) enteredExtremeDepth.Add(unit);
                UnitDrifted?.Invoke(unit);
            }
        }

        private void ResolveTerrainEnd()
        {
            if (!AdvancedTerrainEnabled) return;
            foreach (var unit in roster.Units)
            {
                if (!unit.MaySink || roster.Map[unit.Position].TerrainId != "quicksand") continue;
                unit.QuicksandDepth += 2;
                int height = unit.Definition.Profile.Height;
                Log($"{BattleDamage.Name(unit)} sinks to {unit.QuicksandDepth}″ in quicksand.",
                    detail: $"Failed escape: 2″ deeper vs height {height}″.");
                if (unit.QuicksandDepth > height) damage.QueueStructuralDestruction(unit);
            }
        }
    }
}
