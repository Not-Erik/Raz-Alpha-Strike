using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace AlphaStrike.Battlefield
{
    public sealed class MissionIntegrationTests
    {
        [TestCase(MapSize.Small, ForceScale.Scale1)]
        [TestCase(MapSize.Standard, ForceScale.Scale2)]
        [TestCase(MapSize.Large, ForceScale.Scale3)]
        public void CustomMapCanPrepareEveryMissionWithRolesSwapped(MapSize size, ForceScale scale)
        {
            var center = Hex.FromOffset((int)size / 2, 8);
            var authored = BattlefieldMap.Create(size, hex => hex.Equals(center) ? new Tile("water", -2, waterSurface: 0) : new Tile("clear", 0));
            var obstacle = Hex.FromOffset((int)size / 2 - 2, 6);
            authored.AddBuilding(new BattlefieldBuilding("Authored warehouse", BuildingKind.Medium, 2, new[] { obstacle }));
            var doc = MapDocument.Capture(authored);
            foreach (var kind in MissionTemplates.All)
            foreach (var attacker in new[] { Team.Allied, Team.Enemy })
            {
                var mission = MissionTemplates.Create(kind, attacker, scale, 77);
                var units = ProceduralMapTests.Force(kind == MissionKind.IndividualDuel ? 1 : 4);
                var map = doc.Create(mission, null, out var sites);
                Assert.That(map.BuildingAt(obstacle).Name, Is.EqualTo("Authored warehouse"));
                Assert.That(map[center].WaterDepth, Is.EqualTo(2));
                Assert.That(sites.Any(site => site.Hex.Equals(center) || site.Hex.Equals(obstacle)), Is.False, kind.ToString());
                Assert.That(ProceduralMapGenerator.ValidateEditedMap(map, mission, sites, units, units), Is.Null, kind.ToString());
                var plan = new List<MissionPlacement>();
                Assert.That(MissionPreparation.Plan(map, mission, sites, units, units, 0, 0, plan), Is.Null);
                Assert.That(plan.Count, Is.EqualTo(units.Length * 2));
                var roster = new UnitRoster(map);
                var turn = new BattleTurn(roster, 442u, battlefieldSupport: false);
                BattleDeployment.Install(turn, new SimulationForce(units, commander: 0), new SimulationForce(units, commander: 0),
                    mission, sites, reserveSupport: false);
                Assert.That(turn.RollInitiative(), Is.True);
                foreach (var entry in plan.Where(item => item.Deployment.Turn < 2 && !item.Deployment.Standstill))
                    Assert.That(turn.Mission.Results.Any(item => item.Unit.Definition == entry.Unit && item.Unit.Team == entry.Side &&
                        item.Unit.Position.Equals(entry.Hex)), Is.True, $"{kind} {attacker}: {entry.Side} {entry.Hex}");
            }
        }

        [TestCase(MissionKind.Pursuit, Team.Allied)]
        [TestCase(MissionKind.Retreat, Team.Enemy)]
        public void TurnTwoPursuersAreOpeningForceButFlankWaveRemainsReserve(MissionKind kind, Team attacker)
        {
            var mission = MissionTemplates.Create(kind, attacker, ForceScale.Scale1);
            var deployment = mission.Deployment(attacker, -1, 4);
            Assert.That(deployment.Turn, Is.EqualTo(2));
            Assert.That(deployment.StartingForce, Is.True);
            Assert.That(mission.Deployment(mission.Defender, -1, 4).Edge, Is.EqualTo(deployment.Edge));
            Assert.That(MissionTemplates.Create(MissionKind.Flank, attacker, ForceScale.Scale1)
                .Deployment(attacker, 2, 4).StartingForce, Is.False);
            Assert.That(mission.Purpose(attacker), Is.EqualTo(kind == MissionKind.Pursuit ? ForcePurpose.Raider : ForcePurpose.Standard));
        }

        [Test]
        public void TimingForecastUsesExitCostMoveAllowanceAndActualDeadline()
        {
            var slow = ProceduralMapTests.Force(1)[0];
            var fast = new UnitDefinition("fast-check", "Fast checkpoint", 40, slow.Profile, jumpMove: 40);
            var mission = MissionTemplates.Create(MissionKind.Breakthrough, Team.Allied, ForceScale.Scale1, turns: 1);
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var positions = new List<MissionPlacement>();
            var sites = Array.Empty<MissionSite>();
            Assert.That(MissionPreparation.Plan(map, mission, sites, new[] { slow }, new[] { slow }, 0, 0, positions), Is.Null);
            Assert.That(MissionPreparation.TimingWarnings(map, mission, sites, positions),
                Has.Some.Matches<string>(message => message.Contains("Exit through the defending edge")));
            Assert.That(MissionPreparation.Plan(map, mission, sites, new[] { fast }, new[] { slow }, 0, 0, positions), Is.Null);
            Assert.That(MissionPreparation.TimingWarnings(map, mission, sites, positions),
                Has.None.Matches<string>(message => message.Contains("Exit through the defending edge")));
        }

        [Test]
        public void PursuitWithUnpricedCampaignReinforcementsCanPrepareAndForecast()
        {
            var original = MissionTemplates.Create(MissionKind.Pursuit, Team.Allied, ForceScale.Scale1, 77);
            var infantry = new UnitDefinition("rifles", "Rifle platoon", 6,
                new UnitProfile("Rifles", UnitKind.ConventionalInfantry, true, 0, 4, 1, 0, "1", "0*", "0", 0, 0, 3,
                    motive: GroundMotive.Foot));
            var troops = ProceduralMapTests.Force(4);
            var enemy = troops.Concat(new[] { infantry, infantry }).ToArray();
            var entrants = Enumerable.Range(troops.Length, 2).Select(index =>
                (Team.Enemy, index, new ScenarioUnitStart(turn: 2, freeEntry: true)));
            var layout = new ScenarioLayout(Array.Empty<ScenarioZone>(), entrants, ScenarioVictory.Template, false);
            var mission = new MissionDefinition(original.Kind, original.Attacker, original.Scale, original.TurnLimit,
                original.Objectives, original.Seed, layout);
            var map = MissionBoard.Create(MapSize.Small, mission, null, out var sites);
            var positions = new List<MissionPlacement>();
            Assert.That(MissionPreparation.Plan(map, mission, sites, troops, enemy, 0, 0, positions), Is.Null);
            Assert.That(positions.Count(entry => entry.Unit == infantry && entry.Deployment.Turn == 2), Is.EqualTo(2));
            Assert.That(MissionPreparation.TimingWarnings(map, mission, sites, positions), Is.Not.Null);
            Assert.That(infantry.Profile.Pv, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => CombatPointValue.Adjust(0, 4));
        }

        [Test]
        public void CompositionAndReinforcementErrorsAreExplicit()
        {
            var unit = ProceduralMapTests.Force(3);
            var map = BattlefieldMap.Create(MapSize.Small, _ => new Tile("clear", 0));
            var sites = Array.Empty<MissionSite>();
            var positions = new List<MissionPlacement>();
            var raid = MissionTemplates.Create(MissionKind.ObjectiveRaid, Team.Allied, ForceScale.Scale1);
            Assert.That(MissionPreparation.Plan(map, raid, sites, new[] { unit[1] }, unit, 0, 0, positions), Does.Contain("cargo force"));
            var retreat = MissionTemplates.Create(MissionKind.Retreat, Team.Enemy, ForceScale.Scale1, turns: 1);
            Assert.That(MissionPreparation.Plan(map, retreat, sites, unit, unit, 0, 0, positions), Does.Contain("after the mission ends"));
        }
    }
}
