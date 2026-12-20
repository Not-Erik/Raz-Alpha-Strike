using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private readonly Button missionButton, missionSideButton;
        private MissionKind? selectedMission;
        private Team missionAttacker;
        private int? missionTurnLimit;
        private int missionSeed = 1;
        private readonly Dictionary<string, int> missionVp = new();

        private MissionDefinition SelectedMission() => selectedMission.HasValue
            ? MissionTemplates.Create(selectedMission.Value, missionAttacker, scale, missionSeed, missionTurnLimit, missionVp)
            : null;

        private void PickMission()
        {
            var options = (battleMode == TacticalMode.Legacy ? new[] { ("none", "No mission"), ("random", "Random mission") } :
                new[] { ("random", "Random mission") }).Concat(MissionTemplates.All.Select(kind =>
                (kind.ToString(), MissionTemplates.Title(kind))));
            Pick("Mission template", options, selectedMission?.ToString() ?? "none", key =>
            {
                MissionKind? next = key == "random" ? MissionTemplates.All[SetupRandom().Next(MissionTemplates.All.Count)] :
                    Enum.TryParse<MissionKind>(key, out var kind) ? kind : null;
                if (next != selectedMission) { missionTurnLimit = null; missionVp.Clear(); }
                selectedMission = next;
                Caption(missionButton, selectedMission.HasValue ? MissionTemplates.Title(selectedMission.Value) : "Skirmish");
                RecordArmy();
            });
        }

        private void PickMissionSide()
        {
            var options = new List<(string, string)> { ("Allied", "Allied attacks"), ("Enemy", "Enemy attacks") };
            options.Add(("random", "Random attacking side"));
            if (selectedMission.HasValue)
            {
                options.Add(("briefing", "Mission briefing and deployment"));
                options.Add(("settings", "Mission parameters"));
            }
            Pick("Mission setup", options, missionAttacker.ToString(), key =>
            {
                if (key == "settings") { PickMissionParameters(); return; }
                if (key == "briefing") { OpenMissionBriefing(); return; }
                missionAttacker = key == "random" ? (Team)SetupRandom().Next(2) : Enum.Parse<Team>(key);
                Caption(missionSideButton, missionAttacker + " attacks");
                RecordArmy();
            });
        }

        private void PickMissionParameters()
        {
            var mission = SelectedMission();
            if (mission == null) return;
            var options = new[] { ("turns", $"Turn limit · {mission.TurnLimit}"), ("seed", $"Layout seed · {missionSeed}"),
                ("reset", "Reset mission parameters") }.Concat(mission.Objectives.Select(rule =>
                    (rule.Id, $"{(rule.Side == mission.Attacker ? "Attacker" : "Defender")} · {rule.Name} · {rule.Vp} VP")));
            if (battleMode == TacticalMode.Skirmish) options = options.Where(item => item.Item1 is "seed" or "reset");
            Pick("Mission parameters", options, null, key =>
            {
                if (key == "reset") { missionTurnLimit = null; missionSeed = 1; missionVp.Clear(); RecordArmy(); return; }
                if (key == "turns") { EditNumber("Turn limit", mission.TurnLimit, 1, 50, value => { missionTurnLimit = value; RecordArmy(); }); return; }
                if (key == "seed") { EditNumber("Layout seed", missionSeed, 0, int.MaxValue, value => { missionSeed = value; RecordArmy(); }); return; }
                var objective = mission.Objectives.First(rule => rule.Id == key);
                EditNumber("Victory points", objective.Vp, 0, 10000, value => { missionVp[key] = value; RecordArmy(); });
            });
        }

        private System.Random SetupRandom() => battleMode == TacticalMode.Legacy ? PilotRandomizer.CreateRandom() :
            new System.Random(unchecked((int)automation.BattleSeed ^ missionSeed));

        private void EditNumber(string title, int current, int minimum, int maximum, Action<int> accept) =>
            EditGroupText(title, current.ToString(), text =>
            {
                if (!TryNumber(text, out int value) || value < minimum || value > maximum)
                    throw new InvalidDataException($"Enter a whole number from {minimum} to {maximum}.");
                accept(value);
            });
    }

    public sealed partial class BattlefieldView
    {
        private bool missionScanAim;
        private ArmyBattleSetup missionFixture;

        private void ShowMissionFixture(MissionKind kind) => ShowMissionFixture(kind, MapSize.Small);

        private void ShowMissionFixture(MissionKind kind, MapSize size, MapGenerationSettings? generation = null)
        {
            if (animation.Busy) return;
            var mission = MissionTemplates.Create(kind, Team.Allied, ForceScale.Scale1);
            int count = kind == MissionKind.IndividualDuel ? 1 : 3;
            // Pushback explicitly has a second force. Fixtures use disposable, low-PV profiles.
            var allied = Force(Team.Allied, kind == MissionKind.Pushback ? count + 4 : count);
            var enemy = Force(Team.Enemy, count);
            var setup = new ArmyBattleSetup(allied, enemy, mission, size);
            if (generation.HasValue)
            {
                if (!ProceduralMapGenerator.TryGenerate(size, generation.Value, mission, out var board, out string reason,
                    allied.Units, enemy.Units, allied.Commander, enemy.Commander, nextOptionalRules))
                {
                    hud.ShowHint(reason);
                    return;
                }
                setup.Generated = board;
            }
            missionFixture = setup;
            ShowMap(missionFixture.BoardSize, 0, scenario: BattlefieldFixture.Mission);

            ArmyBattleForce Force(Team side, int number)
            {
                var definitions = new UnitDefinition[number];
                for (int i = 0; i < number; i++)
                {
                    bool infantry = i == 2 && kind == MissionKind.AssetCapture && side == Team.Allied;
                    var profile = new UnitProfile($"{side}-M{i + 1}", infantry ? UnitKind.BattleArmor : UnitKind.BattleMech,
                        true, 12, 4, infantry ? 1 : 2, 1, "2", "2", "1", 0, 4, 3,
                        i == 1 ? new[] { new AbilityTag("PRB", "Active probe") } : null,
                        motive: infantry ? GroundMotive.Foot : GroundMotive.Mech);
                    definitions[i] = new UnitDefinition($"{kind}-{side}-{i}", infantry ? "Capture Team" : $"Mission Unit {i + 1}",
                        infantry ? 6 : 12, profile);
                }
                return new ArmyBattleForce(definitions, new BattlePilot[number], 0, Array.Empty<int>(),
                    Array.Empty<CommandAbility>(), 0, new int[0], Array.Empty<ForceGroup>(), new Guid?[number]);
            }
        }

        private bool BeginMissionScan()
        {
            var mission = units.Turn.Mission;
            var scanner = units.Selected?.State;
            if (mission == null || !mission.AnyScan(scanner)) return false;
            if (missionScanAim)
            {
                missionScanAim = false;
                hud.ShowTransportHint(null);
                return true;
            }
            ClearShot();
            missionScanAim = true;
            hud.ShowTransportHint("Select an enemy unit or facility to scan.");
            hud.RefreshActions();
            return true;
        }

        private bool CancelMissionScan()
        {
            if (!missionScanAim) return false;
            missionScanAim = false;
            hud.ShowTransportHint(null);
            hud.RefreshActions();
            return true;
        }

        private void PickMissionScan(UnitState target, Hex? point)
        {
            var mission = units.Turn.Mission;
            var scanner = units.Selected?.State;
            if (mission != null && (target != null ? mission.StartScan(scanner, target) :
                point.HasValue && mission.StartScan(scanner, point.Value)))
            {
                missionScanAim = false;
                hud.ShowTransportHint(null);
                weaponAvailabilityActor = null;
                hud.ShowTurn(units.Turn);
                EnsureActingSelection();
            }
            else hud.ShowTransportHint("That scan is unavailable.");
        }

        private bool ExecuteMissionMove(MissionMove action) => units.Turn.CanMissionMove(movement.Plan, action) &&
            movement.CommitPlan(movement.Plan, movement.Plan.ArrivalFacing(), map, mission: action);
    }

    internal sealed partial class PrototypeHud
    {
        private Action<MissionKind> openMissionFixture;
        private RectTransform missionPanel;
        private TMP_Text missionText;

        internal void ConfigureMissions(Action<MissionKind> open) => openMissionFixture = open;

        private void DrawMissionFixtures()
        {
            foreach (var mission in MissionTemplates.All)
                AddScenario("Mission · " + MissionTemplates.Title(mission), () => openMissionFixture(mission));
        }

        private void UpdateMissionPanel()
        {
            var mission = turn?.Mission;
            if (mission == null)
            {
                if (missionPanel != null) missionPanel.gameObject.SetActive(false);
                return;
            }
            if (missionPanel == null)
            {
                var button = HudWidgets.Button(canvasRect, "Objective summary", "", () => SetDrawer(Drawer.Objectives));
                missionPanel = (RectTransform)button.transform;
                blocking.Add(missionPanel);
                button.targetGraphic.color = HudWidgets.Title;
                missionText = button.GetComponentInChildren<TMP_Text>();
                missionText.fontSize = 14;
            }
            missionPanel.gameObject.SetActive(true);
            var objectives = mission.VisibleObjectives(missionViewer).ToArray();
            var active = objectives.FirstOrDefault(objective => objective.Status == ObjectiveStatus.Pending);
            missionText.text = $"{mission.Definition.Title}  ·  {turn.Number}/{mission.Definition.TurnLimit}  ·  {mission.Score(Team.Allied)}–{mission.Score(Team.Enemy)} VP" +
                (active.Label == null ? $"\n{objectives.Count(objective => objective.Status == ObjectiveStatus.Complete)} completed" :
                    $"\n{active.Progress}/{active.Required} · {active.Label}");
            HudWidgets.Place(missionPanel, 10, 66, Mathf.Min(340, width * .30f), Mathf.Max(44, touch));
        }

        private void DrawMissionObjectives()
        {
            var mission = turn.Mission;
            if (mission == null) { Paragraph("No objectives assigned to this battlefield."); return; }
            Paragraph($"{mission.Definition.Title} · Turn {turn.Number}/{mission.Definition.TurnLimit}");
            Paragraph($"Allied {mission.Score(Team.Allied)} VP · Enemy {mission.Score(Team.Enemy)} VP");
            foreach (var objective in mission.VisibleObjectives(missionViewer))
                Paragraph($"{objective.Label}\n{objective.Progress}/{objective.Required} · {objective.Status} · {objective.Score} VP");
            foreach (var site in mission.VisibleSites(missionViewer))
                Paragraph($"{site.Name} · {site.Hex.ToOffset()}");
            foreach (var cargo in mission.GroundCargo())
                Paragraph($"Recoverable cargo · {cargo.Hex.ToOffset()} · {cargo.Components}");
        }
    }
}
