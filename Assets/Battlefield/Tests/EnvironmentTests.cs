using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class EnvironmentTests
    {
        private static readonly Hex Home = Hex.FromOffset(6, 8);
        private static readonly Hex Next = Home.Neighbor(HexDirection.North);
        private static readonly Hex Foe = Home.Neighbor(HexDirection.NorthEast);
        private static readonly Hex Far = SupportRules.Offset(Home, HexDirection.North, 3);

        [TestCase(true, 7)]
        [TestCase(false, 0)]
        public void WeatherDarknessWindAndEmiCombineInActualAttackPreview(bool enabled, int modifier)
        {
            var rules = new BattlefieldEnvironment(enabled, BattlefieldLight.Night, BattlefieldWeather.Rain,
                wind: 4, windDirection: HexDirection.North, globalEmi: true);
            var (map, roster, _) = Battle(rules);
            var attacker = Place(roster, Home, Team.Allied, UnitKind.CombatVehicle, GroundMotive.Tracked, "ECM", "PRB");
            var enemy = Place(roster, Far, Team.Enemy);
            var shot = CombatGeometry.Preview(map, attacker, enemy);
            Assert.That(shot.EnvironmentModifier, Is.EqualTo(modifier));
            Assert.That(ElectronicRules.CoverageRadius(attacker), Is.EqualTo(enabled ? 12 : 6));
            Assert.That(ElectronicRules.ProbeRadius(attacker), Is.EqualTo(enabled ? 0 : 9));
        }

        [Test]
        public void SmokeAddsItsDensityAndBlocksInCombinationWithWoodsButClearsAtAltitude()
        {
            var rules = new BattlefieldEnvironment();
            var map = BattlefieldMap.Create(MapSize.Small, hex => new Tile(
                hex.Equals(SupportRules.Offset(Home, HexDirection.North, 2)) ? "woods" : "clear", 0), rules);
            rules.AddZone(Next, EnvironmentalHex.LightSmoke);
            Assert.That(CombatGeometry.Trace(map, Home, Far).Smoke, Is.EqualTo(1));
            rules.AddZone(Next, EnvironmentalHex.HeavySmoke);
            Assert.That(CombatGeometry.Trace(map, Home, Far).BlockedBy, Does.Contain("smoke"));
            Assert.That(CombatGeometry.Trace(map, Home, Far, attackerAltitude: 5, targetAltitude: 5).Smoke, Is.Zero);
        }

        [Test]
        public void LowGravityChangesGroundAndJumpAndCausesThirdConsecutiveOveruseHit()
        {
            var (_, roster, turn) = Battle(new BattlefieldEnvironment(gravity: 0.7m));
            var unit = Place(roster, Home, Team.Allied);
            var enemy = Place(roster, Foe, Team.Enemy);
            Assert.That(unit.GroundMove, Is.EqualTo(17));
            Assert.That(unit.JumpMove, Is.EqualTo(17));
            var north = SupportRules.Offset(Home, HexDirection.North, 7);
            for (int i = 0; i < 4; i++)
            {
                turn.RollInitiative();
                Move(roster, unit, i == 3 ? SupportRules.Offset(north, HexDirection.South, 4) : i == 1 ? Home : north);
                turn.Hold(enemy);
                Assert.That(unit.Readout.Received(CriticalKind.Movement), Is.EqualTo(i >= 2 ? 1 : 0));
                Finish(turn);
            }
        }

        [Test]
        public void HighGravityThinAirAndHotTemperatureUseTheSameEffectiveAllowanceAsThePlanner()
        {
            var (_, roster, _) = Battle(new BattlefieldEnvironment(gravity: 1.2m,
                atmosphere: BattlefieldAtmosphere.Thin, temperature: BattlefieldTemperature.Hot));
            var vehicle = Place(roster, Home, Team.Allied, UnitKind.CombatVehicle, GroundMotive.Hover);
            Assert.That(vehicle.GroundMove, Is.EqualTo(4));
            Assert.That(GroundMovement.TryCost(new Tile("clear", 0), new Tile("ice", 0), vehicle.Definition.Profile, out var ice), Is.True);
            Assert.That(ice, Is.EqualTo(2));
            Assert.That(GroundMovement.TryCost(new Tile("clear", 0), new Tile("ice", 0), out ice), Is.True);
            Assert.That(ice, Is.EqualTo(4));
        }

        [Test]
        public void StormInfantryHasOnlyTheEmergencyMoveAndSuffersEndDamage()
        {
            var (_, roster, turn) = Battle(new BattlefieldEnvironment(wind: 4, windDirection: HexDirection.North));
            var infantry = Place(roster, Home, Team.Allied, UnitKind.ConventionalInfantry, GroundMotive.Foot);
            var enemy = Place(roster, Foe, Team.Enemy);
            turn.RollInitiative();
            Assert.That(infantry.GroundMove, Is.EqualTo(2));
            Assert.That(roster.BeginMovement(infantry, MovementMode.Sprint), Is.Null);
            Move(roster, infantry, Next);
            turn.Hold(enemy);
            Assert.That(turn.IsCombatAttacker(infantry), Is.False);
            Finish(turn);
            Assert.That(infantry.Readout.Armor, Is.EqualTo(9));
        }

        [TestCase(false, 4)]
        [TestCase(true, 2)]
        public void CorrosivePoolDamagesHoverVehiclesWithSealException(bool seal, int points)
        {
            var rules = new BattlefieldEnvironment();
            rules.AddZone(Next, EnvironmentalHex.CorrosivePool);
            var (_, roster, turn) = Battle(rules, hex => hex.Equals(Next) ? new Tile("water", -1) : new Tile("clear", 0));
            var hover = Place(roster, Home, Team.Allied, UnitKind.CombatVehicle, GroundMotive.Hover, seal ? new[] { "SEAL" } : Array.Empty<string>());
            Place(roster, Foe, Team.Enemy);
            turn.RollInitiative();
            Move(roster, hover, Next);
            Assert.That(hover.Readout.Armor, Is.EqualTo(10 - points));
        }

        [TestCase(false, HeatStage.One)]
        [TestCase(true, HeatStage.Cool)]
        public void CrossingFireRecordsHeatUnlessFireResistantAndFireLeavesSmoke(bool resistant, HeatStage expected)
        {
            var rules = new BattlefieldEnvironment(wind: 1, windDirection: HexDirection.North, fireRules: true);
            rules.AddZone(Next, EnvironmentalHex.Fire);
            var (_, roster, turn) = Battle(rules);
            var unit = Place(roster, Home, Team.Allied, abilities: resistant ? new[] { "FR" } : Array.Empty<string>());
            var enemy = Place(roster, Foe, Team.Enemy);
            turn.RollInitiative();
            Move(roster, unit, Next);
            turn.Hold(enemy);
            Finish(turn);
            Assert.That(unit.Readout.Heat, Is.EqualTo(expected));
            Assert.That(rules.At(Next).HasFlag(EnvironmentalHex.Fire), Is.False);
            Assert.That(rules.At(Next.Neighbor(HexDirection.North)).HasFlag(EnvironmentalHex.LightSmoke), Is.True);
        }

        [TestCase(BattlefieldTemperature.Cold, HeatStage.One)]
        [TestCase(BattlefieldTemperature.Normal, HeatStage.Two)]
        [TestCase(BattlefieldTemperature.Hot, HeatStage.Three)]
        public void ExtremeTemperaturesAdjustEndHeatWithoutAddingWeaponDamage(BattlefieldTemperature temperature, HeatStage expected)
        {
            var (_, roster, turn) = Battle(new BattlefieldEnvironment(temperature: temperature));
            var source = Place(roster, Home, Team.Allied);
            var enemy = Place(roster, Next, Team.Enemy);
            turn.RollInitiative();
            turn.Hold(source);
            turn.Hold(enemy);
            int baseline = turn.PreviewAttack(source, enemy).MaximumDamage;
            Assert.That(turn.PreviewAttack(source, enemy, 2).MaximumDamage, Is.EqualTo(baseline + 2));
            Assert.That(turn.DeclareAttack(source, enemy, overheat: 2), Is.True);
            Finish(turn);
            Assert.That(source.Readout.Heat, Is.EqualTo(expected));
        }

        [Test]
        public void SearchlightActivatesDuringEndAndIlluminatesNearbyTargets()
        {
            var (map, roster, turn) = Battle(new BattlefieldEnvironment(light: BattlefieldLight.Moonless));
            var source = Place(roster, Home, Team.Allied);
            var tank = Place(roster, Far, Team.Enemy, UnitKind.CombatVehicle, GroundMotive.Tracked);
            turn.RollInitiative();
            turn.Hold(source);
            turn.Hold(tank);
            Assert.That(turn.SwitchSearchlight(source), Is.False);
            turn.FinishCombatSide(Team.Allied);
            turn.FinishCombatSide(Team.Enemy);
            turn.AdvanceEnd();
            turn.AdvanceEnd();
            Assert.That(CombatGeometry.Preview(map, tank, source).EnvironmentModifier, Is.EqualTo(3));
            Assert.That(turn.SwitchSearchlight(source), Is.True);
            Assert.That(CombatGeometry.Preview(map, tank, source).EnvironmentModifier, Is.Zero);
        }

        private static (BattlefieldMap, UnitRoster, BattleTurn) Battle(BattlefieldEnvironment rules, Func<Hex, Tile> tiles = null)
        {
            var map = BattlefieldMap.Create(MapSize.Small, tiles ?? (_ => new Tile("clear", 0)), rules);
            var roster = new UnitRoster(map);
            int index = 0;
            int[] initiative = { 1, 1, 6, 6 };
            return (map, roster, new BattleTurn(roster, () => initiative[index++ % initiative.Length],
                sprintingEnabled: true, combatDie: () => 3, criticalDie: () => 3));
        }

        private static UnitState Place(UnitRoster roster, Hex point, Team team, UnitKind kind = UnitKind.BattleMech,
            GroundMotive motive = GroundMotive.Mech, params string[] abilities)
        {
            var profile = new UnitProfile("ENV", kind, true, 0, 3, 2, 2, "3", "3", "3", 2, 10, 8,
                Array.ConvertAll(abilities, code => new AbilityTag(code, "")), motive: motive);
            var definition = new UnitDefinition("environment", "Environmental trial", 12, profile, jumpMove: 12);
            Assert.That(roster.TryPlace(definition, team, point, HexDirection.North, out var unit), Is.True);
            return unit;
        }

        private static void Move(UnitRoster roster, UnitState unit, Hex point)
        {
            var route = roster.BeginMovement(unit);
            Assert.That(route, Is.Not.Null);
            Assert.That(route.LockWaypoint(point) && route.LockDestination() && route.Confirm(HexDirection.North), Is.True);
        }

        private static void Finish(BattleTurn turn)
        {
            Assert.That(turn.FinishCombatSide(Team.Allied), Is.True);
            Assert.That(turn.FinishCombatSide(Team.Enemy), Is.True);
            while (turn.Phase == TurnPhase.End) Assert.That(turn.AdvanceEnd(), Is.True);
        }
    }
}
