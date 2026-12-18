using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class BuildingTests
    {
        private static readonly Hex Home = Hex.FromOffset(6, 8);
        private static readonly Hex Door = Home.Neighbor(HexDirection.North);
        private static readonly Hex Annex = Door.Neighbor(HexDirection.NorthEast);
        private static readonly Hex Outside = Door.Neighbor(HexDirection.North);

        [TestCase(BuildingKind.Light, 3, 2)]
        [TestCase(BuildingKind.Medium, 4, 4)]
        [TestCase(BuildingKind.Heavy, 12, 6)]
        [TestCase(BuildingKind.Hardened, 20, 8)]
        [TestCase(BuildingKind.HeavyCastle, 80, null)]
        [TestCase(BuildingKind.HardenedCastle, 160, null)]
        public void ReplacementTableUsesWholeBuildingCapacity(BuildingKind kind, int cf, int? capacity)
        {
            var profile = BuildingProfile.For(kind);
            Assert.That(profile.DefaultCf, Is.EqualTo(cf));
            Assert.That(profile.Capacity, Is.EqualTo(capacity));
        }

        [Test]
        public void InfantryEntryUsesOneHighestFloorSlotAcrossTheFootprint()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Heavy, 3, Door, Annex);
            var infantry = Place(roster, Home, Team.Allied, UnitKind.ConventionalInfantry);
            var reserve = Place(roster, Home.Neighbor(HexDirection.South), Team.Allied, UnitKind.BattleArmor);
            var mech = Place(roster, Home.Neighbor(HexDirection.NorthWest), Team.Allied);
            Place(roster, Outside, Team.Enemy);
            turn.RollInitiative();
            Assert.That(roster.BeginMovement(mech).SetBuildingEntry(true), Is.False);
            var plan = roster.BeginMovement(infantry);
            Assert.That(plan.SetBuildingEntry(true) && plan.LockWaypoint(Door), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(2));
            Assert.That(plan.LockWaypoint(Annex), Is.False, "A Load ends the route in the building.");
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(infantry.BuildingPosition, Is.EqualTo(BuildingPosition.Interior));
            Assert.That(infantry.BuildingFloor, Is.EqualTo(2));
            Assert.That(building.Cf, Is.EqualTo(12));
            Assert.That(roster.TryPlace(reserve.Definition, reserve.Team, Annex, reserve.Facing, out _), Is.False);
            Assert.That(roster.BeginMovement(reserve).CanChooseBuildingEntry(true), Is.False);
            Assert.That(roster.BeginMovement(reserve).IsReachable(Annex), Is.True, "The other hex remains available for rooftop movement.");
        }

        [Test]
        public void OrdinaryElevationSelectionOnlyOffersTheRoof()
        {
            var (map, roster, turn) = Battle();
            Add(map, BuildingKind.Heavy, 2, Door);
            var mech = Place(roster, Home, Team.Allied);
            Place(roster, Outside, Team.Enemy);
            turn.RollInitiative();
            var plan = roster.BeginMovement(mech);
            var options = new List<int?>();
            plan.CollectDestinationElevations(Door, options);
            Assert.That(options, Is.EqualTo(new int?[] { 2 }));
            Assert.That(plan.ChooseDestinationElevation(Door, null), Is.False);
            Assert.That(plan.LockWaypoint(Door), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(mech.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
        }

        [Test]
        public void JumpSelectsTheRoofAndRejectsHeightsAboveJumpAllowance()
        {
            var (map, roster, turn) = Battle();
            Add(map, BuildingKind.Heavy, 3, Door);
            Add(map, BuildingKind.Heavy, 13, Annex);
            var armor = Place(roster, Home, Team.Allied, UnitKind.BattleArmor);
            Place(roster, Outside, Team.Enemy);
            turn.RollInitiative();
            var plan = roster.BeginMovement(armor, MovementMode.Jump);
            Assert.That(plan.IsReachable(Annex), Is.False);
            Assert.That(plan.PreviewBuildingLevel(Door), Is.EqualTo(3));
            Assert.That(plan.LockWaypoint(Door) && plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(armor.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
        }

        [Test]
        public void OnlyUnloadOpensAnExteriorRouteFromAnInterior()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Heavy, 3, Home, Door);
            var infantry = Place(roster, Home, Team.Allied, UnitKind.ConventionalInfantry);
            Place(roster, Hex.FromOffset(15, 16), Team.Enemy);
            turn.RollInitiative();
            var plan = roster.BeginMovement(infantry);
            var outside = Home.Neighbor(HexDirection.South);
            Assert.That(plan.IsReachable(outside), Is.False);
            Assert.That(roster.BeginMovement(infantry, MovementMode.Jump), Is.Null);
            Assert.That(plan.SetBuildingEntry(false), Is.True);
            Assert.That(plan.IsReachable(Door), Is.False);
            Assert.That(plan.LockWaypoint(outside), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(2));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.South), Is.True);
            Assert.That(infantry.BuildingPosition, Is.EqualTo(BuildingPosition.Ground));
            Assert.That(infantry.BuildingFloor, Is.Zero);
            Assert.That(infantry.Carrier, Is.Null);
            Assert.That(building.Cf, Is.EqualTo(12));
        }

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void AdjacentInteriorsUseAbsoluteElevationAndPreserveProtection(int targetHeight, bool legal)
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile("clear", hex.Equals(Door) ? 1 : 0));
            var roster = new UnitRoster(map);
            var turn = new BattleTurn(roster, new Queue<int>(new[] { 1, 1, 6, 6 }).Dequeue, combatDie: () => 5);
            Add(map, BuildingKind.Heavy, 3, Home);
            var building = Add(map, BuildingKind.Heavy, targetHeight, Door);
            var attacker = Place(roster, Home, Team.Allied, UnitKind.ConventionalInfantry);
            var defender = Place(roster, Door, Team.Enemy, UnitKind.BattleArmor, HexDirection.South);
            StartCombat(turn, attacker, defender);
            Assert.That(attacker.LevelOn(map[Home]), Is.EqualTo(2));
            Assert.That(defender.LevelOn(map[Door]), Is.EqualTo(targetHeight));
            Assert.That(turn.PreviewAttack(attacker, defender).Legal, Is.EqualTo(legal));
            Assert.That(turn.DeclareAttack(attacker, defender), Is.EqualTo(legal));
            if (!legal) return;
            turn.FinishCombatSide(Team.Allied);
            Assert.That(building.Cf, Is.EqualTo(9));
            Assert.That(defender.Readout.Armor, Is.EqualTo(6));
        }

        [Test]
        public void LiveBuildingBlocksLowLosButHighObserversCanSeeOverIt()
        {
            var (map, _, _) = Battle();
            Add(map, BuildingKind.Heavy, 4, Door);
            Assert.That(CombatGeometry.Trace(map, Home, Outside).BlockedBy, Does.Contain("building"));
            Assert.That(CombatGeometry.Trace(map, Home, Outside, attackerAltitude: 4, targetAltitude: 4).BlockedBy, Is.Null);
        }

        [Test]
        public void InfantryRequiresBuildingAttackAndDiesInsideOnCollapse()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Medium, 2, Door, Annex);
            var attacker = Place(roster, Home, Team.Allied);
            var infantry = Place(roster, Annex, Team.Enemy, UnitKind.ConventionalInfantry);
            var log = new List<string>();
            turn.DetailedHistoryLogged += (message, _, detail) => log.Add(message + " " + detail);
            StartCombat(turn, attacker, infantry);
            Assert.That(turn.PreviewAttack(attacker, infantry).Legal, Is.False);
            Assert.That(turn.DeclareBuildingAttack(attacker, Door), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(building.Collapsed, Is.True);
            Assert.That(map[Door].TerrainId, Is.EqualTo("rubble"));
            Assert.That(map[Annex].BuildingHeight, Is.Zero);
            Assert.That(infantry.Readout.Armor, Is.EqualTo(5));
            Assert.That(infantry.IsDestroyed, Is.False);
            Assert.That(log, Has.Some.Contains("5 building hit − 2 infantry absorption → 3"));
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(infantry.IsDestroyed, Is.True);
        }

        [Test]
        public void RooftopBattleArmorTakesNormalCollapseDamageAndFallsToGround()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Light, 2, Door);
            var armor = Place(roster, Home, Team.Allied, UnitKind.BattleArmor);
            var attacker = Place(roster, Outside, Team.Enemy, facing: HexDirection.South);
            turn.RollInitiative();
            var plan = roster.BeginMovement(armor);
            Assert.That(plan.PreviewBuildingLevel(Door), Is.EqualTo(2));
            Assert.That(plan.LockWaypoint(Door) && plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(armor.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
            Assert.That(armor.LevelOn(map[Door]), Is.EqualTo(2));
            Assert.That(turn.Hold(attacker), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(turn.DeclareBuildingAttack(attacker, Door), Is.True);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            Assert.That(building.Collapsed, Is.True);
            Assert.That(armor.Readout.Armor, Is.EqualTo(7));
            Assert.That(armor.IsDestroyed, Is.False);
            Assert.That(armor.LevelOn(map[Door]), Is.Zero);
        }

        [Test]
        public void RoofAndInteriorAtDifferentHexesShareWeightAndCollapseImmediately()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Light, 2, Door, Annex);
            var climber = Place(roster, Home, Team.Allied);
            var defender = Place(roster, Annex, Team.Enemy, UnitKind.BattleArmor);
            turn.RollInitiative();
            var plan = roster.BeginMovement(climber);
            Assert.That(plan.LockWaypoint(Door) && plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(building.Collapsed, Is.True);
            Assert.That(climber.Readout.Armor, Is.EqualTo(7));
            Assert.That(defender.IsDestroyed, Is.True);
            Assert.That(climber.BuildingPosition, Is.EqualTo(BuildingPosition.Ground));
        }

        [Test]
        public void WallBlocksInteriorEntryButCanBeClimbedOrBreached()
        {
            var (map, roster, turn) = Battle();
            var wall = new BattlefieldBuilding("Wall", BuildingKind.Light, 1, new[] { Door }, 2, wall: true);
            map.AddBuilding(wall);
            var attacker = Place(roster, Home, Team.Allied);
            var other = Place(roster, Outside, Team.Enemy);
            turn.RollInitiative();
            var move = roster.BeginMovement(attacker);
            Assert.That(move.CanChooseBuildingEntry(true), Is.False);
            Assert.That(move.PreviewBuildingLevel(Door), Is.EqualTo(1));
            Assert.That(move.LockWaypoint(Door) && move.LockedCost == 6, Is.True);
            turn.Hold(attacker);
            turn.Hold(other);
            Assert.That(turn.PreviewBuildingMelee(attacker, Door, out var melee), Is.True);
            Assert.That(melee.TargetDamage, Is.EqualTo(2));
            Assert.That(turn.DeclareBuildingMelee(attacker, Door), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(wall.Collapsed, Is.True);
            Assert.That(GroundMovement.TryCost(map[Home], map[Door], out int cost), Is.True);
            Assert.That(cost, Is.EqualTo(4));
        }

        [Test]
        public void ArtilleryDamagesAConnectedFootprintOncePerBlast()
        {
            var (map, roster, turn) = Battle();
            var building = Add(map, BuildingKind.Heavy, 3, Door, Annex);
            var cannon = Place(roster, Home, Team.Allied, specials: new[] { new AbilityTag("ART-S", "") });
            var defender = Place(roster, Door, Team.Enemy, UnitKind.BattleArmor);
            StartCombat(turn, cannon, defender);
            Assert.That(turn.PreviewArtillery(cannon, 0, Door, defender).Legal, Is.False);
            Assert.That(turn.DeclareArtillery(cannon, 0, Door), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(building.Cf, Is.EqualTo(10));
        }

        [Test]
        public void PlacementRejectsNonInfantryAndLowerInteriorCells()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile("clear", hex.Equals(Annex) ? 1 : 0));
            var roster = new UnitRoster(map);
            Add(map, BuildingKind.Light, 2, Door, Annex);
            var infantry = Place(roster, Home, Team.Allied, UnitKind.BattleArmor);
            var mech = Place(roster, Outside, Team.Enemy);
            Assert.That(roster.TryPlace(mech.Definition, mech.Team, Annex, mech.Facing, out _), Is.False);
            Assert.That(roster.TryPlace(infantry.Definition, infantry.Team, Door, infantry.Facing, out _), Is.False);
            Assert.That(roster.TryPlace(infantry.Definition, infantry.Team, Annex, infantry.Facing, out var occupant), Is.True);
            Assert.That(occupant.LevelOn(map[Annex]), Is.EqualTo(2));
        }

        [Test]
        public void FireConsumesTwoCfAcrossAConnectedFootprintAndStopsAfterCollapse()
        {
            var environment = new BattlefieldEnvironment(fireRules: true);
            var (map, roster, turn) = Battle(environment);
            var building = Add(map, BuildingKind.Medium, 2, Door, Annex);
            environment.AddZone(Door, EnvironmentalHex.Fire);
            environment.AddZone(Annex, EnvironmentalHex.Fire);
            var attacker = Place(roster, Home, Team.Allied);
            var defender = Place(roster, Outside, Team.Enemy);
            StartCombat(turn, attacker, defender);
            EndTurn(turn);
            Assert.That(building.Cf, Is.EqualTo(2));
            StartCombat(turn, attacker, defender);
            EndTurn(turn);
            Assert.That(building.Collapsed, Is.True);
            Assert.That(environment.At(Door).HasFlag(EnvironmentalHex.Fire), Is.False);
            Assert.That(environment.At(Annex).HasFlag(EnvironmentalHex.Fire), Is.False);
        }

        [Test]
        public void HullDownReservesMovementAndPersistsUntilTheUnitMoves()
        {
            var (map, roster, turn) = Battle();
            var unit = Place(roster, Home, Team.Allied);
            var enemy = Place(roster, Outside, Team.Enemy, facing: HexDirection.South);
            turn.RollInitiative();
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.HullDownAvailable, Is.EqualTo(3));
            Assert.That(plan.CycleHullDownAttempts() && plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.HullDown, Is.True);
            Assert.That(turn.Hold(enemy), Is.True);
            var preview = CombatGeometry.Preview(map, enemy, unit);
            Assert.That(preview.Target, Is.EqualTo(1));
            Assert.That(preview.Cover, Is.Zero);
            Assert.That(CombatGeometry.Preview(map, unit, enemy).Damage.Points, Is.EqualTo(4));
            EndTurn(turn);
            turn.RollInitiative();
            var exit = roster.BeginMovement(unit);
            Assert.That(exit.Remaining, Is.EqualTo(8));
            Assert.That(exit.LockWaypoint(Home.Neighbor(HexDirection.South)) && exit.LockDestination() &&
                exit.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.HullDown, Is.False);
        }

        [Test]
        public void InfantryFieldworksCompleteAtEndAndChangeCombatLegalityAndTmm()
        {
            var (map, roster, turn) = Battle();
            var infantry = Place(roster, Home, Team.Allied, UnitKind.ConventionalInfantry);
            var enemy = Place(roster, Outside, Team.Enemy, facing: HexDirection.South);
            turn.RollInitiative();
            Assert.That(turn.PrepareInfantry(infantry, OptionalBattleRules.DiggingIn), Is.True);
            Assert.That(map.FieldworkAt(Home), Is.False);
            Assert.That(turn.Hold(enemy), Is.True);
            Assert.That(turn.IsCombatAttacker(infantry), Is.False);
            EndTurn(turn);
            Assert.That(infantry.DiggingIn, Is.False);
            Assert.That(map.FieldworkAt(Home), Is.True);
            var covered = CombatGeometry.Preview(map, enemy, infantry);
            Assert.That(covered.Target, Is.EqualTo(2));
            turn.RollInitiative();
            Assert.That(turn.PrepareInfantry(infantry, OptionalBattleRules.HitTheDeck), Is.True);
            Assert.That(infantry.HitTheDeck, Is.True);
        }

        [TestCase(22, WeaponRange.Extreme, 6, 4, AttackMethod.Standard)]
        [TestCase(31, WeaponRange.Horizon, 8, 2, AttackMethod.MultipleAttackRolls)]
        [TestCase(31, WeaponRange.Horizon, 8, 2, AttackMethod.DualFactor)]
        public void ExpandedRangesRequireFriendlySensorLosAndReduceLongDamage(int range, WeaponRange bracket, int modifier, int damage, AttackMethod method)
        {
            var map = BattlefieldMap.Create(MapSize.Large, _ => new Tile("clear", 0));
            var roster = new UnitRoster(map);
            var attacker = Place(roster, new Hex(2, 6), Team.Allied, facing: HexDirection.NorthEast);
            var target = Place(roster, new Hex(2 + range, 6 - range / 2), Team.Enemy);
            int initiative = 0;
            int[] dice = { 1, 1, 6, 6 };
            var turn = new BattleTurn(roster, () => dice[initiative++ % dice.Length], method: method, combatDie: () => 6);
            Assert.That(CombatGeometry.Preview(map, attacker, target).Reason, Does.Contain("observer"));
            var ally = Place(roster, target.Position.Neighbor(HexDirection.North), Team.Allied);
            turn.RollInitiative();
            var units = new[] { attacker, ally, target };
            while (turn.Phase == TurnPhase.Movement)
                foreach (var unit in units)
                    if (turn.CanMove(unit)) Assert.That(turn.Hold(unit), Is.True);
            var preview = turn.PreviewAttack(attacker, target);
            Assert.That(preview.RangeObserver, Is.SameAs(ally));
            Assert.That(preview.Range, Is.EqualTo(bracket));
            Assert.That(preview.DistanceModifier, Is.EqualTo(modifier));
            Assert.That(preview.Damage.Points, Is.EqualTo(damage));
            Assert.That(turn.MaxOverheat(attacker, preview), Is.Zero);
            Assert.That(turn.DeclareAttack(attacker, target), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            var result = turn.CombatResults[0];
            Assert.That(result.TargetDamage, Is.EqualTo(damage));
            Assert.That(result.Calculations, Has.Some.Contains("sensor LOS"));
        }

        [TestCase(2, 1, false)]
        [TestCase(6, 0, true)]
        public void PlantedFieldsUseActualInterveningDistance(int cells, int modifier, bool blocked)
        {
            var from = Hex.FromOffset(6, 3);
            var target = Hex.FromOffset(6, 4 + cells);
            var map = BattlefieldMap.Create(MapSize.Small, hex =>
                new Tile(hex.Q == from.Q && hex.R > from.R && hex.R < target.R ? "planted-fields" : "clear", 0));
            TurnForOptionalRange(new UnitRoster(map));
            var sight = CombatGeometry.Trace(map, from, target);
            Assert.That(sight.BlockedBy != null, Is.EqualTo(blocked));
            Assert.That(sight.Fields, Is.EqualTo(modifier));
        }

        [Test]
        public void ExtremeDepthChecksBedOccupantsBeforeCombat()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Home) ? new Tile("water", -11) : new Tile("clear", 0));
            var roster = new UnitRoster(map);
            int index = 0;
            int[] dice = { 1, 1, 6, 6 };
            var turn = new BattleTurn(roster, () => dice[index++ % dice.Length], criticalDie: () => 4);
            var log = new List<string>();
            turn.DetailedHistoryLogged += (message, _, detail) => log.Add(message + " " + detail);
            var underwater = Place(roster, Home, Team.Allied);
            var enemy = Place(roster, Outside, Team.Enemy);
            turn.RollInitiative();
            Assert.That(turn.Hold(underwater) && turn.Hold(enemy), Is.True);
            Assert.That(turn.Phase, Is.EqualTo(TurnPhase.Combat));
            Assert.That(log, Has.Some.Contains("immediate pressure check"));
            Assert.That(log, Has.Some.Contains("extreme water depth"));
        }

        [Test]
        public void MinefieldToggleDoesNotDisableOtherBattlefieldSupport()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var turn = new BattleTurn(new UnitRoster(map), 1u, alliedBsp: 5,
                optionalRules: OptionalBattleRules.All & ~OptionalBattleRules.Minefields);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightMines), Is.False);
            Assert.That(turn.PurchaseSupport(Team.Allied, BattlefieldSupport.LightStrike), Is.True);
        }

        private static BattleTurn TurnForOptionalRange(UnitRoster roster) => new(roster, 1u);

        private static BattlefieldBuilding Add(BattlefieldMap map, BuildingKind type, int height, params Hex[] footprint)
        {
            var building = new BattlefieldBuilding("Test structure", type, height, footprint);
            map.AddBuilding(building);
            return building;
        }

        private static (BattlefieldMap, UnitRoster, BattleTurn) Battle(BattlefieldEnvironment environment = null)
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0), environment);
            var roster = new UnitRoster(map);
            int index = 0;
            int[] initiative = { 1, 1, 6, 6 };
            return (map, roster, new BattleTurn(roster, () => initiative[index++ % initiative.Length],
                combatDie: () => 5, criticalDie: () => 3));
        }

        private static UnitState Place(UnitRoster roster, Hex at, Team team, UnitKind kind = UnitKind.BattleMech,
            HexDirection facing = HexDirection.North, AbilityTag[] specials = null, int move = 12)
        {
            var motive = kind is UnitKind.ConventionalInfantry or UnitKind.BattleArmor ? GroundMotive.Foot : GroundMotive.Mech;
            var profile = new UnitProfile("URB-1", kind, true, 0, 4, 2, 2, "5", "5", "5", 0, 8, 5, specials, motive: motive);
            Assert.That(roster.TryPlace(new UnitDefinition("urban", "Urban test", move, profile, jumpMove: 12),
                team, at, facing, out var unit), Is.True);
            return unit;
        }

        private static void StartCombat(BattleTurn turn, UnitState allied, UnitState enemy)
        {
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.Hold(allied), Is.True);
            Assert.That(turn.Hold(enemy), Is.True);
        }

        private static void EndTurn(BattleTurn turn)
        {
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            while (turn.Phase == TurnPhase.End) Assert.That(turn.AdvanceEnd(), Is.True);
        }
    }
}
