using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        public event Action<BattlefieldBuilding> BuildingChanged;
        private readonly HashSet<BattlefieldBuilding> burningStructures = new();
        private readonly BattleDamage immediateStructuralDamage;

        private static int StructuralWeight(UnitState unit) => unit.Definition.Profile?.Kind == UnitKind.ConventionalInfantry
            ? 0 : unit.Definition.Profile?.Size ?? 0;

        public bool PreviewBuildingMelee(UnitState attacker, Hex hex, out PhysicalAttackPreview preview)
        {
            preview = default;
            if (!IsCombatAttacker(attacker) || Mission?.AllowsPhysical(attacker) == false ||
                !roster.Map.Contains(hex) || !roster.Map.HasStructureAt(hex)) return false;
            var map = roster.Map;
            var profile = attacker.Definition.Profile;
            var kind = profile.HasAbility("MEL") ? PhysicalAttackIntent.Mel : PhysicalAttackIntent.Standard;
            int level = attacker.LevelOn(map[attacker.Position]);
            var structure = map[hex];
            var bridge = map.LiveBridgeAt(hex);
            int bottom = bridge?.DeckLevel ?? structure.Elevation;
            int top = bridge?.DeckLevel ?? (structure.Elevation + structure.BuildingHeight);
            if (!profile.AllowsPhysical(kind) || attacker.Airborne || attacker.UsedVtolMovement ||
                attacker.Position.Distance(hex) > 1 || level < bottom - 1 || level > top + 1 ||
                !attacker.Position.Equals(hex) && profile.HasFacing && !CombatGeometry.InArc(attacker.Position, attacker.Facing, hex)) return false;
            var sight = CombatGeometry.Trace(map, attacker.Position, hex, targetBuilding: true, attackerProfile: profile,
                attackerAltitude: CombatGeometry.SightAltitude(map, attacker), targetAltitude: bridge?.DeckLevel, targetPoint: bridge != null);
            if (sight.BlockedBy != null) return false;
            int movement = attacker.Movement == MovementMode.Jump ? 2 : CombatGeometry.AttackerMovementModifier(attacker);
            int itsm = profile.HasAbility("I-TSM") ? 2 : 0;
            int specialist = attacker.HasSpa(PilotAbility.MeleeSpecialist) ? -1 : 0;
            int tsmDamage = itsm != 0 || profile.HasAbility("TSM") && attacker.Readout.Heat != HeatStage.Cool ? 1 : 0;
            int master = attacker.HasSpa(PilotAbility.MeleeMaster) ? (profile.Size + 1) / 2 : 0;
            int fist = attacker.HasSpa(PilotAbility.FistFire) ? (attacker.WeaponDamage(WeaponRange.Short).Points + 1) / 2 : 0;
            int zwei = attacker.HasSpa(PilotAbility.Zweihander) ? 1 : 0;
            int sword = kind == PhysicalAttackIntent.Mel && attacker.HasSpa(PilotAbility.Swordsman) ? 1 : 0;
            int mel = kind == PhysicalAttackIntent.Mel ? 1 : 0;
            int pilot = master + fist + zwei + sword;
            int points = profile.Size + tsmDamage + pilot + mel;
            var environment = map.Environment?.AttackModifiers(map, attacker, attacker.Position, hex, weapon: false) ?? default;
            var steps = new PhysicalDefenseSteps(points, points, points, points);
            var audit = new PhysicalAttackFactors((movement, profile.FireControlPenalty, 0, 0, itsm, specialist, 0, 0, 0),
                (profile.Size, 0, mel, 0, 0, tsmDamage, 0, master, fist, zwei, sword), default,
                new TargetAttackFactors(-4, 0, 0, 0, 0, 0), environment, sight.Smoke, (steps, steps, default, default));
            preview = new PhysicalAttackPreview(kind, attacker.Position, attacker.Facing, 0, profile.Skill,
                profile.FireControlPenalty + movement + itsm + specialist, -4, sight.Woods ? 1 : 0, sight.Cover ? 1 : 0,
                sight.Underwater ? 1 : 0, points, 0, 0, 0, 0, pilotDamage: pilot,
                environment: environment.Total + sight.Smoke, audit: audit);
            return preview.Number <= 12;
        }

        public bool DeclareBuildingMelee(UnitState attacker, Hex hex)
        {
            if (!PreviewBuildingMelee(attacker, hex, out var preview)) return false;
            declared.Add(attacker);
            attacks.Add(new AttackDeclaration(attacker, null, hex, physical: preview));
            Log($"{BattleDamage.Name(attacker)} declares {preview.Kind} against {roster.Map.StructureAt(hex).Name}.");
            return true;
        }

        private void CheckBuildingWeight(BattlefieldBuilding building)
        {
            if (building == null || building.Collapsed) return;
            int weight = 0;
            foreach (var unit in roster.Units)
            {
                if (unit.Airborne || unit.OnBridgeDeck || unit.IsDestroyed || roster.Map.BuildingAt(unit.Position) != building) continue;
                var profile = unit.Definition.Profile;
                if (profile?.HasAnyAbility("LG", "VLG", "SLG") == true && !building.IsHangar)
                {
                    DamageBuilding(building, building.Cf, $"{BattleDamage.Name(unit)} exceeds structural size limits", immediate: true);
                    return;
                }
                weight += StructuralWeight(unit);
            }
            if (building.Profile.Capacity is not { } capacity) return;
            Log(null, detail: $"{building.Name} weight: combined size {weight} vs capacity {capacity} (conventional infantry count as 0).");
            if (weight > capacity) DamageBuilding(building, building.Cf, $"overload {weight}/{capacity}", immediate: true);
        }

        internal void ResolveBuildingMovement(MovementPlan plan)
        {
            var map = roster.Map;
            var unit = plan.Unit;
            if (map.Buildings.Count == 0 || plan.CommittedMode == MovementMode.Standstill) return;
            var finalBuilding = map.BuildingAt(unit.Position);
            if (plan.Mode != MovementMode.Jump && !plan.IsFlight && unit.Definition.Profile?.IsInfantry != true)
            {
                for (int i = 1; i < plan.LockedPath.Count; i++)
                {
                    Hex from = plan.LockedPath[i - 1], to = plan.LockedPath[i];
                    var previous = map.BuildingAt(from);
                    var next = map.BuildingAt(to);
                    bool leavesRoof = plan.LockedBridge[i - 1].Altitude.HasValue ||
                        i == 1 && plan.StartingBuildingLevel > 0 && previous?.Height == plan.StartingBuildingLevel;
                    bool arrivesRoof = plan.LockedBridge[i].Altitude.HasValue ||
                        i == plan.LockedPath.Count - 1 && unit.BuildingPosition == BuildingPosition.Roof;
                    if (from.Equals(to)) continue;
                    if (previous != null && previous == next && !leavesRoof && !arrivesRoof)
                        DamageBuilding(previous, 2, $"interior travel by {BattleDamage.Name(unit)} (2 inches)", traveler: unit, travelerInside: true, immediate: true);
                    else
                    {
                        if (previous != null && !leavesRoof)
                            DamageBuilding(previous, 1, $"exit by {BattleDamage.Name(unit)} (1 interior inch)", traveler: unit, immediate: true);
                        if (next != null && !arrivesRoof)
                            DamageBuilding(next, 1, $"entry by {BattleDamage.Name(unit)} (1 interior inch)", traveler: unit, travelerInside: true, immediate: true);
                    }
                }
            }
            CheckBuildingWeight(finalBuilding);
            FlushStructuralEffects();
        }

        private void FlushStructuralEffects()
        {
            if (!immediateStructuralDamage.HasPending) return;
            bool loss = false;
            immediateStructuralDamage.Apply(roster, unit =>
            {
                loss = true;
                UnitDestroyed?.Invoke(unit);
            }, unit => VtolCrashed?.Invoke(unit), unit => PassengerChanged?.Invoke(unit), maintenance: false);
            if (loss) CheckConclusion(true);
        }

        private void DamageBuilding(BattlefieldBuilding building, int points, string source, UnitState traveler = null,
            bool travelerInside = false, bool immediate = false)
        {
            if (building != null && Mission?.ProtectStructure(building) == true) return;
            if (!ReduceConstruction(building, points, source)) return;
            if (building.Collapsed)
            {
                var effects = immediate ? immediateStructuralDamage : damage;
                Log($"{building.Name} collapses into {building.Rubble}.",
                    detail: $"{building.Kind}, height {building.Height}; collapse base {building.Profile.CollapsePerFourLevels} × " +
                        $"{Math.Max(1, building.Height / 4)} height groups; +1 on the roof.");
                foreach (var unit in roster.Units)
                {
                    if (unit == traveler || roster.Map.BuildingAt(unit.Position) != building || unit.Airborne) continue;
                    DropOccupant(effects, unit, building, unit.BuildingPosition == BuildingPosition.Roof, unit.BuildingPosition == BuildingPosition.Interior);
                }
                if (traveler != null && travelerInside) DropOccupant(effects, traveler, building, roof: false, inside: true);
                roster.BuildingCollapsed();
            }
            BuildingChanged?.Invoke(building);
        }

        private void DropOccupant(BattleDamage effects, UnitState unit, BattlefieldBuilding building, bool roof, bool inside)
        {
            if (!roof && !inside) return;
            if (roster.Map.BuildingAt(unit.Position) == building)
            {
                unit.BuildingPosition = BuildingPosition.Ground;
                unit.BuildingFloor = 0;
            }
            if (inside && unit.Definition.Profile?.IsInfantry == true)
            {
                Log($"{BattleDamage.Name(unit)} is buried in {building.Name}.", detail: "Interior infantry/BA: automatic destruction from collapse.");
                effects.QueueStructuralDestruction(unit);
                return;
            }
            int points = building.CollapseDamage(roof);
            Log($"{BattleDamage.Name(unit)} takes {points} collapse damage.",
                detail: $"Unabsorbed collapse damage = {building.Profile.CollapsePerFourLevels} × {Math.Max(1, building.Height / 4)} + {(roof ? 1 : 0)} rooftop.");
            effects.RecordHazard(unit, points);
        }

        private bool SameInterior(UnitState attacker, BattlefieldBuilding building) =>
            attacker.BuildingPosition == BuildingPosition.Interior && roster.Map.BuildingAt(attacker.Position) == building;

        private int BuildingAbsorption(BattlefieldBuilding building, UnitState unit, UnitState attacker, bool directlyTargeted = true)
        {
            int rating = unit.Definition.Profile?.IsInfantry == true ? building.Profile.InfantryAbsorption : building.Profile.UnitAbsorption;
            if (attacker?.HasCommand(CommandAbility.Siege) == true) rating /= 2;
            if (attacker == null || !SameInterior(attacker, building)) return rating;
            return directlyTargeted && attacker.Definition.Profile?.IsInfantry == true ? 0 : rating / 2;
        }

        private void RecordBuildingAttack(AttackResult result)
        {
            var shot = result.Declaration;
            var map = roster.Map;
            if (shot.Building is { } bridgePoint && map.LiveBridgeAt(bridgePoint) is { } bridge)
            {
                DamageBridge(bridge, result.TargetDamage, "direct bridge attack");
                return;
            }
            if (shot.Building is { } rubble && map.BuildingAt(rubble) is { Collapsed: true } destroyed)
            {
                Log(null, detail: $"{destroyed.Name} already collapsed; no CF remains to absorb this attack.");
                return;
            }
            if (shot.Building is { } hex && map.BuildingAt(hex) is { Collapsed: false } building)
            {
                // Apply the hit to each exposed infantry occupant before resolving collapse.
                foreach (var unit in roster.Units)
                {
                    if (map.BuildingAt(unit.Position) != building || unit.BuildingPosition != BuildingPosition.Interior ||
                        unit.Definition.Profile?.IsInfantry != true) continue;
                    int absorption = BuildingAbsorption(building, unit, shot.Attacker, directlyTargeted: false);
                    int delivered = Math.Max(0, result.TargetDamage - absorption);
                    Log(null, detail: $"{BattleDamage.Name(unit)} collateral: {result.TargetDamage} building hit − {absorption} infantry absorption → {delivered}.");
                    damage.RecordHazard(unit, delivered);
                }
                DamageBuilding(building, result.TargetDamage, "direct building attack");
                return;
            }
            var target = shot.Target;
            int damageToUnit = result.TargetDamage;
            int before = target == null ? 0 : Health(target);
            BattlefieldBuilding shielding = null;
            if (target?.BuildingPosition == BuildingPosition.Interior) shielding = map.BuildingAt(target.Position);
            if (shielding == null && shot.Weapon.ShieldingWall is { } wall &&
                map.BuildingAt(wall) is { IsWall: true } coverWall) shielding = coverWall;
            if (shielding is { Collapsed: false } && target != null)
            {
                int absorption = BuildingAbsorption(shielding, target, shot.Attacker);
                int absorbed = Math.Min(damageToUnit, absorption);
                damageToUnit -= absorbed;
                Log(null, detail: $"{shielding.Name} absorbs min({result.TargetDamage}, {absorption}) = {absorbed}; " +
                    $"{BattleDamage.Name(target)} receives {damageToUnit}.");
                damage.Record(result, CombatD6, damageToUnit);
                DamageBuilding(shielding, absorbed, "damage absorbed for occupant or wall cover");
            }
            else damage.Record(result, CombatD6);
            if (target != null) NoteMorale(target, before - Health(target), result.TargetHeat > 0, shot.Attacker,
                inferno: shot.Weapon.Mode == WeaponMode.Inferno && shot.Weapon.InfernoConversion > 0);
            if (shot.Weapon.CoverBuilding is { } coverPoint)
                DamageBuilding(map.BuildingAt(coverPoint), result.CoverBuildingDamage, "miss by 1–2 into building cover");
        }

        private int ApplyAreaShelter(UnitState target, int points)
        {
            if (points <= 0 || target.BuildingPosition != BuildingPosition.Interior ||
                roster.Map.BuildingAt(target.Position) is not { Collapsed: false } building) return points;
            int absorption = BuildingAbsorption(building, target, null);
            int delivered = Math.Max(0, points - absorption);
            Log(null, detail: $"{BattleDamage.Name(target)} blast: {points} − {building.Name} absorption {absorption} → {delivered}.");
            return delivered;
        }

        private void RecordHomingDamage(UnitState target, int points, bool natural)
        {
            int delivered = ApplyAreaShelter(target, points);
            damage.RecordArtillery(target, delivered, natural, area: false, combatDie: CombatD6);
            if (delivered < points) DamageBuilding(roster.Map.BuildingAt(target.Position), points - delivered, "homing damage absorbed");
        }

        private int ArtilleryBlastRing(Hex impact, int impactLevel, UnitState target, int radius)
        {
            int horizontalHexes = impact.Distance(target.Position);
            if (horizontalHexes > radius) return horizontalHexes;
            long verticalInches = Math.Abs((long)target.LevelOn(roster.Map[target.Position]) - impactLevel);
            int ring = BlastRing(roster.Map, impact, impactLevel, target, radius);
            Log(null, detail: $"{BattleDamage.Name(target)} blast distance: {2 * horizontalHexes} horizontal + " +
                $"{verticalInches} vertical inches → ring {ring} of {radius}.");
            return ring;
        }

        internal static int BlastRing(BattlefieldMap map, Hex point, int level, UnitState target, int radius)
        {
            int horizontal = point.Distance(target.Position);
            if (horizontal > radius) return horizontal;
            // A hex is two horizontal inches; logical elevation levels are one vertical inch.
            long vertical = Math.Abs((long)target.LevelOn(map[target.Position]) - level);
            return (int)Math.Min(int.MaxValue, horizontal + (vertical + 1) / 2);
        }

        private void DamageBuildingsInBlast(Hex impact, int radius, Func<int, int> pointsAt, string source)
        {
            foreach (var building in roster.Map.Buildings)
            {
                if (building.Collapsed) continue;
                int distance = int.MaxValue;
                foreach (var point in building.Footprint) distance = Math.Min(distance, point.Distance(impact));
                if (distance <= radius) DamageBuilding(building, pointsAt(distance), $"{source}, nearest footprint hex {distance} hexes away");
            }
            foreach (var bridge in roster.Map.Bridges)
            {
                if (bridge.Collapsed) continue;
                int distance = int.MaxValue;
                foreach (var point in bridge.Footprint) distance = Math.Min(distance, point.Distance(impact));
                if (distance <= radius) DamageBridge(bridge, pointsAt(distance), $"{source}, nearest deck hex {distance} hexes away");
            }
        }

        private bool TickBuildingFire(Hex point)
        {
            if (roster.Map.BuildingAt(point) is not { Collapsed: false } building) return false;
            if (burningStructures.Add(building)) DamageBuilding(building, 2, "End-phase structural fire", immediate: true);
            return !building.Collapsed;
        }
    }
}
