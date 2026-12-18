using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class BridgeTests
    {
        private static readonly Hex Deck = Hex.FromOffset(6, 8);
        private static readonly Hex FarDeck = Deck.Neighbor(HexDirection.North);
        private static readonly Hex Approach = Deck.Neighbor(HexDirection.South);
        private static readonly Hex FarBank = FarDeck.Neighbor(HexDirection.North);
        private static readonly Hex Side = Deck.Neighbor(HexDirection.SouthEast);
        private static readonly Hex Opposite = Deck.Neighbor(HexDirection.NorthWest);

        [Test]
        public void ConnectedWaterHasOneSurfaceWithIndependentUnclampedDepth()
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Deck) ? new Tile("water", 3, waterSurface: 3) :
                hex.Equals(FarDeck) ? new Tile("water", -12, waterSurface: 3) : new Tile("clear", 0));
            Assert.That(map[Deck].WaterDepth, Is.Zero);
            Assert.That(map[FarDeck].WaterDepth, Is.EqualTo(15));
            Assert.That(map[FarDeck].SurfaceElevation, Is.EqualTo(3));
            Assert.Throws<System.ArgumentException>(() => BattlefieldMap.Create(MapSize.Small, hex =>
                hex.Equals(Deck) ? new Tile("water", 1, waterSurface: 1) :
                hex.Equals(FarDeck) ? new Tile("water", 0) : new Tile("clear", 0)));
        }

        [Test]
        public void DeckCrossesDeepWaterAtPavedCostWithoutChangingBed()
        {
            var map = Map(14);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Approach, Team.Allied, 4);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Deck), Is.True);
            Assert.That(plan.IsReachable(Deck), Is.True);
            Assert.That(plan.LockWaypoint(Deck), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(4));
            Assert.That(plan.LockWaypoint(FarDeck), Is.True);
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.LevelOn(map[FarDeck]), Is.EqualTo(1));
            Assert.That(unit.OnBridgeDeck, Is.True);
            Assert.That(map[FarDeck].WaterDepth, Is.EqualTo(14));
            Assert.That(map[FarDeck].WaterSurface, Is.Zero);
            Assert.That(map[FarDeck].Elevation, Is.EqualTo(-14));
        }

        [Test]
        public void ClearRouteCanPassBelowDeckButCannotStopUnderAnotherUnit()
        {
            var map = Map(0, deckLevel: 2);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Side, Team.Allied, 2);
            Place(roster, Deck, Team.Enemy, 4, onDeck: true);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Below), Is.True);
            Assert.That(plan.IsReachable(Deck), Is.False);
            var route = new List<Hex>();
            var elevations = new List<FlightStep>();
            Assert.That(plan.Preview(Opposite, route, elevations), Is.True);
            Assert.That(route, Is.EqualTo(new[] { Side, Deck, Opposite }));
            Assert.That(elevations[1].Altitude, Is.Null);
            Assert.That(CombatGeometry.Trace(map, Side, Opposite).BlockedBy, Is.Null);
        }

        [Test]
        public void OverweightEntryCollapsesDeckAndKeepsUnderlyingTerrain()
        {
            var map = Map(1, cf: 2);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Approach, Team.Allied, 4);
            var other = Place(roster, FarDeck, Team.Enemy, 1, onDeck: true);
            var turn = Turn(roster);
            var log = new List<string>();
            turn.DetailedHistoryLogged += (message, _, detail) => log.Add(message + " " + detail);
            Assert.That(turn.RollInitiative(), Is.True);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Deck), Is.True);
            Assert.That(plan.LockWaypoint(Deck), Is.True);
            Assert.That(plan.IsReachable(FarBank), Is.False);
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(map.BridgeAt(Deck).Collapsed, Is.True);
            Assert.That(unit.LevelOn(map[Deck]), Is.EqualTo(-1));
            Assert.That(other.OnBridgeDeck, Is.False);
            Assert.That(unit.Readout.Armor, Is.EqualTo(7));
            Assert.That(other.Readout.Armor, Is.EqualTo(7));
            Assert.That(map[Deck].WaterDepth, Is.EqualTo(1));
            Assert.That(log, Has.Some.Contains("2 vertical inches ÷ 3, rounded up = 1"));
        }

        [Test]
        public void WeaponDamageReducesSharedCfAndCollapsesIntoProhibitedWater()
        {
            var map = Map(3, cf: 4);
            var roster = new UnitRoster(map);
            var attacker = Place(roster, Approach, Team.Allied, 4);
            var truck = Place(roster, FarDeck, Team.Enemy, 2, onDeck: true, vehicle: true);
            var turn = Turn(roster);
            Assert.That(turn.RollInitiative(), Is.True);
            Assert.That(turn.Hold(attacker) && turn.Hold(truck), Is.True);
            Assert.That(turn.DeclareBuildingAttack(attacker, Deck), Is.True);
            turn.FinishCombatSide(Team.Allied);
            Assert.That(map.BridgeAt(FarDeck).Cf, Is.Zero);
            turn.FinishCombatSide(Team.Enemy);
            while (turn.Phase == TurnPhase.End && turn.Conclusion == BattleConclusion.Ongoing)
                Assert.That(turn.AdvanceEnd(), Is.True);
            Assert.That(truck.IsDestroyed, Is.True);
            Assert.That(map[FarDeck].WaterDepth, Is.EqualTo(3));
        }

        [Test]
        public void RoofEntrancesConnectAcrossAnElevatedSpan()
        {
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            map.AddBuilding(new BattlefieldBuilding("West", BuildingKind.Heavy, 3, new[] { Approach }));
            map.AddBuilding(new BattlefieldBuilding("East", BuildingKind.Heavy, 3, new[] { FarBank }));
            map.AddBridge(new BattlefieldBridge("Skybridge", 6, 3, new[] { Deck, FarDeck },
                new BridgeAccess(Deck, Approach, roof: true), new BridgeAccess(FarDeck, FarBank, roof: true)));
            var roster = new UnitRoster(map);
            var unit = Place(roster, Approach.Neighbor(HexDirection.South), Team.Allied, 2, battleArmor: true);
            var enemy = Place(roster, Hex.FromOffset(14, 14), Team.Enemy, 2);
            var turn = Turn(roster);
            Assert.That(turn.RollInitiative(), Is.True);
            var climb = roster.BeginMovement(unit);
            Assert.That(climb.LockWaypoint(Approach) && climb.LockDestination() && climb.Confirm(HexDirection.North), Is.True);
            Assert.That(turn.Hold(enemy), Is.True);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            while (turn.Phase == TurnPhase.End) Assert.That(turn.AdvanceEnd(), Is.True);
            if (turn.Phase == TurnPhase.Initiative) Assert.That(turn.RollInitiative(), Is.True);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.SetBridgePreference(BridgeRoutePreference.Deck), Is.True);
            Assert.That(plan.LockWaypoint(FarBank), Is.True);
            Assert.That(plan.LockedPath, Is.EqualTo(new[] { Approach, Deck, FarDeck, FarBank }));
            Assert.That(plan.LockedCost, Is.EqualTo(6));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.BuildingPosition, Is.EqualTo(BuildingPosition.Roof));
            Assert.That(unit.LevelOn(map[FarBank]), Is.EqualTo(3));
            Assert.That(map.BuildingAt(FarBank).Cf, Is.EqualTo(12));
        }

        [Test]
        public void LowBridgeRejectsPlacementAndGroundRoutesIncludingIntermediateHexes()
        {
            var map = Map(0, deckLevel: 1);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Side, Team.Allied, 2);
            Assert.That(roster.TryPlace(unit.Definition, Team.Allied, Deck, HexDirection.North, out _), Is.False);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.ChooseDestinationElevation(Deck, null), Is.False);
            var path = new List<Hex>();
            Assert.That(plan.Preview(Opposite, path), Is.True);
            Assert.That(path.Contains(Deck) || path.Contains(FarDeck), Is.False);
        }

        [TestCase(3, new int[] { 0, 3 })]
        [TestCase(4, new int[] { 0, 2, 4 })]
        public void StackedDecksOfferOnlyHeightsWithClearanceAndCommitExactSurface(int upper, int[] expected)
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex =>
                new Tile("clear", hex.Equals(Deck.Neighbor(HexDirection.SouthWest)) ? 2 : 0));
            var upperBank = Deck.Neighbor(HexDirection.SouthWest);
            map.AddBridge(new BattlefieldBridge("Upper", 8, upper, new[] { Deck }, new BridgeAccess(Deck, upperBank)));
            map.AddBridge(new BattlefieldBridge("Lower", 8, 2, new[] { Deck }, new BridgeAccess(Deck, Approach)));
            var roster = new UnitRoster(map);
            var unit = Place(roster, Approach, Team.Allied, 2);
            var plan = roster.BeginMovement(unit);
            var levels = new List<int?>();
            plan.CollectDestinationElevations(Deck, levels);
            Assert.That(levels.ConvertAll(level => level ?? 0), Is.EqualTo(expected));
            Assert.That(plan.ChooseDestinationElevation(Deck, null) && plan.LockWaypoint(Deck), Is.True);
            Assert.That(plan.ChangeLockedElevation(upper), Is.True);
            Assert.That(plan.LockedBridge[^1].Altitude, Is.EqualTo(upper));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.True);
            Assert.That(unit.BridgeDeckLevel, Is.EqualTo(upper));
        }

        [Test]
        public void NewlyObstructedLockedRouteCannotCommit()
        {
            var map = Map(0, deckLevel: 3);
            var roster = new UnitRoster(map);
            var unit = Place(roster, Side, Team.Allied, 2);
            var plan = roster.BeginMovement(unit);
            Assert.That(plan.ChooseDestinationElevation(Deck, null) && plan.LockWaypoint(Deck), Is.True);
            Assert.That(plan.LockWaypoint(Opposite), Is.True);
            map.AddBridge(new BattlefieldBridge("Low deck", 8, 1, new[] { Deck }, new BridgeAccess(Deck, Approach)));
            Assert.That(plan.LockDestination() && plan.Confirm(HexDirection.North), Is.False);
            Assert.That(unit.Position, Is.EqualTo(Side));
        }

        private static BattlefieldMap Map(int depth, int cf = 8, int deckLevel = 1)
        {
            var map = BattlefieldMap.Create(MapSize.Small, hex => hex.Equals(Deck) || hex.Equals(FarDeck) ?
                new Tile("water", -depth) : new Tile("clear", 0));
            map.AddBridge(new BattlefieldBridge("Crossing", cf, deckLevel, new[] { Deck, FarDeck },
                new BridgeAccess(Deck, Approach), new BridgeAccess(FarDeck, FarBank)));
            return map;
        }

        private static UnitState Place(UnitRoster roster, Hex hex, Team team, int size, bool onDeck = false, bool vehicle = false, bool battleArmor = false)
        {
            var profile = new UnitProfile("BR-1", vehicle ? UnitKind.CombatVehicle : battleArmor ? UnitKind.BattleArmor : UnitKind.BattleMech, true, 0, 4, size, 2,
                "5", "5", "5", 0, 8, 5, motive: vehicle ? GroundMotive.Tracked : battleArmor ? GroundMotive.Foot : GroundMotive.Mech);
            Assert.That(roster.TryPlace(new UnitDefinition("bridge", "Bridge test", 12, profile), team, hex,
                team == Team.Allied ? HexDirection.North : HexDirection.South, out var unit, onBridgeDeck: onDeck), Is.True);
            return unit;
        }

        private static BattleTurn Turn(UnitRoster roster)
        {
            int index = 0;
            int[] initiative = { 1, 1, 6, 6 };
            return new BattleTurn(roster, () => initiative[index++ % initiative.Length], combatDie: () => 5, criticalDie: () => 3);
        }
    }
}
