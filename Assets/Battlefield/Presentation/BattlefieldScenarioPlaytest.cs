using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private AiDifficulty? scenarioPriorDifficulty;
        private ScenarioFile ActiveScenario => fixture == BattlefieldFixture.ConstructedArmy ? constructedBattle?.Scenario : null;

        private void RecoverScenarioDifficulty(BattlefieldFixture next)
        {
            if (scenarioPriorDifficulty is not { } prior ||
                next == BattlefieldFixture.ConstructedArmy && constructedBattle?.Scenario != null) return;
            scenarioPriorDifficulty = null;
            SetManualAiDifficulty(prior);
        }

        private void ValidateScenarioEditor(bool play)
        {
            try
            {
                var setup = PrepareScenario(ScenarioSnapshot(), hud.ScenarioCatalog, mapLibrary, out var warnings);
                mapEditor.Validation(true, warnings.Count == 0 ? "Scenario passed validation" : $"{warnings.Count} unopposed route warnings");
                mapEditor.Status(warnings.Count == 0 ? "Ready to playtest." : warnings[0]);
                if (!play)
                {
                    if (warnings.Count > 0) mapEditor.Choose("Unopposed route forecast", warnings.Select((hint, i) => (i.ToString(), hint)), _ => { });
                    return;
                }
                if (warnings.Count == 0) Launch();
                else mapEditor.Confirm("Scenario route warnings", warnings[0] + "\nPlaytest this setup?", "Playtest", Launch);

                void Launch()
                {
                    HideEditorPreview();
                    HideScenarioMarkers();
                    mapEditorSuspended = true;
                    scenarioPlaytest = true;
                    hud.SetMapEditor(mapEditor, false);
                    if (!StartArmyBattle(setup))
                    {
                        scenarioPlaytest = false;
                        ReturnFromMapArmyBuilder();
                        mapEditor.Status("Wait for the active animation.");
                    }
                }
            }
            catch (Exception error) when (ArmyLibrary.FileError(error) || error is InvalidOperationException)
            {
                mapEditor.Validation(false, error.Message);
                mapEditor.Status(error.Message);
            }
        }

        internal static ArmyBattleSetup PrepareScenario(ScenarioFile file, LocalUnitDatabase catalog, MapLibrary maps,
            out IReadOnlyList<string> warnings)
        {
            file.Validate(maps);
            if (catalog == null) throw new InvalidDataException("Load the local unit catalog to resolve both forces.");
            if (file.Forces.Any(force => force == null || force.Units.Length == 0))
                throw new InvalidDataException("Both scenario forces need units. Use Force (H) to open Army Builder.");
            if (file.TacticalMode == TacticalMode.Sandbox && file.Forces.Sum(force => force.Units.Length) > ArmyBuilderView.TacticalPopulationLimit)
                throw new InvalidDataException($"A battle supports at most {ArmyBuilderView.TacticalPopulationLimit} units across both forces.");
            var document = file.GetMap();
            var mission = file.Definition(document);
            var field = document.Create(mission, null, out var sites, file.Rules);
            ValidateScenarioGeometry(field, mission, sites);
            var rules = new ArmySetupRules(file.PilotAbilities, file.Rules.HasFlag(OptionalBattleRules.SpecialCommand),
                file.BattlefieldSupport, file.Rules.HasFlag(OptionalBattleRules.Minefields), file.Ammunition);
            var forces = file.Forces.Select(saved =>
            {
                var draft = ArmyDraft.FromFile(catalog, saved);
                draft.Year = file.Year;
                draft.Scale = file.Scale;
                draft.Historical = file.Historical;
                if (file.TacticalMode == TacticalMode.Sandbox)
                {
                    draft.CustomBudget = draft.SandboxPvOverride ?? file.SandboxSharedPv;
                    draft.CustomCapacity = draft.SandboxCapacityOverride ?? file.SandboxSharedCapacity;
                }
                else draft.FactionRestriction = draft.PvRestriction = draft.CapacityRestriction = null;
                draft.MapOverride = document.Size;
                draft.ScaleSupportEnabled = rules.Support;
                var issue = draft.Blocks(rules).FirstOrDefault();
                if (issue != null) throw new InvalidDataException($"{saved.Name} · {issue}");
                return draft.Snapshot();
            }).ToArray();
            var positions = new List<MissionPlacement>();
            var placement = MissionPreparation.Plan(field, mission, sites, forces[0].Units, forces[1].Units,
                forces[0].Commander, forces[1].Commander, positions);
            if (placement != null) throw new InvalidDataException(placement);
            foreach (var side in new[] { Team.Allied, Team.Enemy })
            for (int i = 0; i < forces[(int)side].Support.Count; i++)
                if (forces[(int)side].Support[i] > 0 && !mission.AllowsSupport(side, (BattlefieldSupport)i))
                    throw new InvalidDataException($"{side} reserves support unavailable to this mission.");
            ValidateScenarioObjectives(field, mission, sites, forces);
            warnings = MissionPreparation.TimingWarnings(field, mission, sites, positions);
            var automation = new ArmyAutomation(file.AlliedAi && file.EnemyAi ? ArmyPlayback.Visual : ArmyPlayback.Manual,
                file.AlliedDifficulty, file.EnemyDifficulty, file.BattleSeed, 1);
            return new ArmyBattleSetup(forces[0], forces[1], mission, document.Size, automation)
            { Edited = document, Scenario = file, Mode = file.TacticalMode };
        }

        private static void ValidateScenarioGeometry(BattlefieldMap map, MissionDefinition mission, IReadOnlyList<MissionSite> sites)
        {
            foreach (var zone in mission.Layout.Zones)
            {
                if (zone.FirstTurn > mission.TurnLimit)
                    throw new InvalidDataException($"{zone.Side} {zone.Kind} opens after the time limit.");
                if (zone.Kind != ScenarioZoneKind.Extraction) continue;
                if (zone.Cells.Any(point =>
                {
                    var (col, row) = point.ToOffset();
                    return col > 0 && col < map.Width - 1 && row > 0 && row < map.Height - 1;
                })) throw new InvalidDataException("Extraction zones must use the map boundary.");
            }
            _ = new BattleTurn(new UnitRoster(map), 1u).ConfigureMission(mission, sites);
        }

        private static void ValidateScenarioObjectives(BattlefieldMap map, MissionDefinition mission,
            IReadOnlyList<MissionSite> sites, ArmyBattleForce[] forces)
        {
            if (MissionPreparation.ScheduleIssue(mission) is string schedule) throw new InvalidDataException(schedule);
            if (mission.Layout.Victory != ScenarioVictory.Elimination && !mission.Duel && mission.Objectives.All(item => item.Vp == 0))
                throw new InvalidDataException("A VP victory condition needs an objective that awards VP.");
            foreach (var objective in mission.Objectives)
            {
                int deadline = objective.Deadline == 0 ? mission.TurnLimit : objective.Deadline;
                if (objective.Kind == ObjectiveKind.Deny && string.IsNullOrEmpty(objective.Alternative))
                    throw new InvalidDataException($"{objective.Name} must name the opposing objective it denies.");
                if (objective.Dependency is { } link)
                {
                    var before = mission.Objectives.First(item => item.Id == link);
                    int earliest = before.AtDeadline ? (before.Deadline > 0 ? before.Deadline : mission.TurnLimit) :
                        before.FirstTurn + before.ConsecutiveTurns - 1;
                    if (earliest > deadline)
                        throw new InvalidDataException($"{objective.Name} expires before its prerequisite.");
                }
                if (objective.Site is ("ownHalf" or "enemyHalf") && mission.Home(Team.Allied) == mission.Home(Team.Enemy))
                    throw new InvalidDataException($"{objective.Name} requires distinct home edges.");
                bool positioned = objective.Kind is ObjectiveKind.Hold or ObjectiveKind.Reach ||
                    objective.Kind == ObjectiveKind.Scan && objective.Site != null && objective.Site != "units-or-line";
                bool groupedSite = objective.Site switch
                {
                    "enemyHalf" or "ownHalf" or "centerLine" or "farEdge" => true,
                    "cargo" => sites.Any(site => site.Cargo),
                    "sites" => sites.Any(site => site.Structure != null),
                    "outposts" => sites.Any(site => site.Id.StartsWith("outpost", StringComparison.Ordinal)),
                    _ => false
                };
                bool present = sites.Any(site => site.Id == objective.Site);
                if (positioned && !present && !groupedSite || objective.Hidden && !present && !groupedSite)
                    throw new InvalidDataException($"{objective.Name} refers to a missing site or zone.");
                if (objective.Kind is ObjectiveKind.Extract or ObjectiveKind.DeliverCargo &&
                    !mission.ExitCells(map, objective.Side, objective.FirstTurn, deadline).Any())
                    throw new InvalidDataException($"{objective.Name} needs an extraction hex in its scoring window.");
                if (objective.Kind is ObjectiveKind.RecoverCargo or ObjectiveKind.DeliverCargo && !sites.Any(site => site.Cargo))
                    throw new InvalidDataException($"{objective.Name} needs a cargo site.");
                bool rosterGoal = objective.Kind is ObjectiveKind.Eliminate or ObjectiveKind.Damage or ObjectiveKind.Reach or
                    ObjectiveKind.Hold or ObjectiveKind.Extract or ObjectiveKind.Survive or ObjectiveKind.CaptureUnit;
                bool authoredCount = mission.Layout.CustomObjectives && rosterGoal && objective.Measure == ObjectiveMeasure.Count &&
                    !(objective.Kind == ObjectiveKind.Hold && objective.Site == "centerLine");
                if (authoredCount || objective.UnitType != null || objective.EligiblePilots.Count > 0)
                {
                    if (objective.Kind is ObjectiveKind.ProtectAsset or ObjectiveKind.DestroyAsset or ObjectiveKind.Deny ||
                        objective.Kind == ObjectiveKind.Scan && objective.Site != null)
                        throw new InvalidDataException($"{objective.Name} scores a site or linked outcome rather than individual units.");
                    Team side = objective.CountsOpponents
                        ? (objective.Side == Team.Allied ? Team.Enemy : Team.Allied) : objective.Side;
                    var force = forces[(int)side];
                    int eligible = Enumerable.Range(0, force.Units.Count)
                        .Count(i => objective.Includes(force.Units[i].Profile.Kind, force.Pilots[i]?.Id));
                    if (objective.EligiblePilots.Any(id => !force.Pilots.Any(pilot => pilot?.Id == id)) || eligible == 0)
                        throw new InvalidDataException($"{objective.Name} has missing or incompatible eligible roster entries.");
                    if (authoredCount && objective.Required > eligible)
                        throw new InvalidDataException($"{objective.Name} requires {objective.Required} units but only {eligible} are eligible.");
                }
            }
        }
    }
}
