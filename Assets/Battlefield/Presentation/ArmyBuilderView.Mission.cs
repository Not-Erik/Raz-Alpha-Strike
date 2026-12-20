using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private ArmyDraft.RandomSettings MissionForceDefaults(Team side, ArmyDraft draft) => MissionForceDefaults(SelectedMission(), side, draft);

        private static ArmyDraft.RandomSettings MissionForceDefaults(MissionDefinition mission, Team side, ArmyDraft draft)
        {
            var defaults = ArmyRandomForceView.DefaultSettings(draft);
            if (mission == null) return defaults;
            int count = mission.Kind switch
            {
                MissionKind.IndividualDuel => 1,
                MissionKind.TeamDuel => Math.Max(2, defaults.Count),
                _ => defaults.Count
            };
            return new ArmyDraft.RandomSettings(defaults.Target, count, defaults.Skill, defaults.Classes, defaults.SizeWeights,
                defaults.Pilots, defaults.Training, mission.Purpose(side), defaults.Experience, defaults.Composition);
        }

        private string PrepareMissionMap(ArmyBattleSetup setup, out BattlefieldMap map, out IReadOnlyList<MissionSite> sites,
            MapGenerationSettings? requestedRecipe = null)
        {
            map = null;
            sites = Array.Empty<MissionSite>();
            if (setup.Mode != TacticalMode.Legacy && setup.Mission != null &&
                MissionPreparation.ScheduleIssue(setup.Mission) is string schedule) return schedule;
            var allied = setup.Force(Team.Allied);
            var enemy = setup.Force(Team.Enemy);
            try
            {
                if (setup.Edited != null)
                {
                    map = setup.Edited.Create(setup.Mission, null, out sites, generationRules());
                    return ProceduralMapGenerator.ValidateEditedMap(map, setup.Mission, sites,
                        allied.Units, enemy.Units, allied.Commander, enemy.Commander);
                }
                if (useProcedural || requestedRecipe.HasValue)
                {
                    if (!ProceduralMapGenerator.TryGenerate(setup.BoardSize, requestedRecipe ?? generation, setup.Mission, out var generated,
                        out var error, allied.Units, enemy.Units, allied.Commander, enemy.Commander, generationRules())) return error;
                    setup.Generated = generated;
                    map = generated.Create(setup.Mission, null, out sites, generationRules());
                    return null;
                }
                if (setup.Mission != null)
                {
                    map = MissionBoard.Create(setup.BoardSize, setup.Mission, null, out sites, optional: generationRules());
                    return MissionPreparation.Plan(map, setup.Mission, sites, allied.Units, enemy.Units,
                        allied.Commander, enemy.Commander, new List<MissionPlacement>());
                }
                return null;
            }
            catch (ArgumentException error) { return error.Message; }
        }

        private void OpenMissionBriefing()
        {
            var definition = SelectedMission();
            if (definition == null) return;
            if (drafts.Any(draft => draft.Slots.Any(slot => slot.Definition == null)))
            { Notify("Resolve missing unit definitions to preview this mission."); return; }
            ArmyBattleSetup setup;
            try { setup = BuildSetup(definition); }
            catch (InvalidOperationException problem) { Notify(problem.Message); return; }
            var error = PrepareMissionMap(setup, out var map, out var sites);
            OpenMissionBriefing(setup, map, sites, error);
        }

        private void OpenMissionBriefing(ArmyBattleSetup setup, BattlefieldMap map, IReadOnlyList<MissionSite> sites,
            string issue = null, bool confirmLaunch = false)
        {
            ClosePopup();
            ShowHint(null);
            var mission = setup.Mission;
            popup = Panel(root, "Mission briefing", new Color(0, 0, 0, .7f));
            HudWidgets.Fill(popup);
            float w = Mathf.Min(width - 24, 990), h = Mathf.Min(height - 24, 640);
            var view = Panel(popup, "Mission briefing content", HudWidgets.Graphite);
            HudWidgets.Place(view, (width - w) / 2, (height - h) / 2, w, h);
            var bar = Panel(view, "Mission header", HudWidgets.Title);
            HudWidgets.Place(bar, 0, 0, w, 42);
            var title = HudWidgets.Label(bar, "Mission title", $"{mission.Title}  ·  {mission.TurnLimit} turns  ·  {setup.BoardSize}  ·  {mission.Scale}", 20);
            HudWidgets.Place(title.rectTransform, 10, 0, w - 20, 42);
            var plan = new List<MissionPlacement>();
            var allied = setup.Force(Team.Allied);
            var enemy = setup.Force(Team.Enemy);
            if (map != null && issue == null)
                issue = MissionPreparation.Plan(map, mission, sites, allied.Units, enemy.Units, allied.Commander, enemy.Commander, plan);
            var timing = map != null && issue == null ? MissionPreparation.TimingWarnings(map, mission, sites, plan) : Array.Empty<string>();
            float left = w * .46f;
            if (map != null)
            {
                var display = new GameObject("Mission deployment map", typeof(RectTransform), typeof(RawImage), typeof(MapPreviewImage));
                display.transform.SetParent(view, false);
                var picture = display.GetComponent<RawImage>();
                picture.raycastTarget = false;
                HudWidgets.Anchor(picture.rectTransform, 0, 1);
                float aspect = display.GetComponent<MapPreviewImage>().Draw(picture, map, mission, sites,
                    allied.Units.Count, enemy.Units.Count, plan, showExits: true);
                float pictureHeight = Mathf.Min(h - 146, (left - 18) / aspect);
                HudWidgets.Place(picture.rectTransform, (left - pictureHeight * aspect) / 2, 53, pictureHeight * aspect, pictureHeight);
            }
            var legend = HudWidgets.Label(view, "Mission map legend",
                "Blue / red · deployment or entry\nBright edge · extraction  |  Gold · public site", 14);
            HudWidgets.Place(legend.rectTransform, 12, h - 95, left - 18, 42);
            var scroll = BrowserList.CreateScroll(view, "Mission objectives and restrictions", out var content);
            HudWidgets.Place((RectTransform)scroll.transform, left, 50, w - left - 12, h - 105);
            var lines = new List<string>();
            if (issue != null) lines.Add("<color=#F08080>" + issue + "</color>");
            foreach (var side in new[] { mission.Attacker, mission.Defender })
            {
                bool attacking = side == mission.Attacker;
                lines.Add($"<color=#D4A34F>{SideName(side)} · {(attacking ? "Attacker" : "Defender")} · {mission.Purpose(side)}</color>");
                foreach (var group in plan.Where(entry => entry.Side == side).GroupBy(entry => entry.Deployment)
                    .OrderBy(group => group.Key.Turn))
                    lines.Add(group.Key.Turn == 0 ? $"{group.Count()} deployed before initiative" :
                        $"{group.Count()} enter from the {EdgeName(group.Key.Edge)} on turn {group.Key.Turn}" +
                        (group.Key.Standstill ? " after Movement" : " during Movement"));
                foreach (var edge in (HomeEdge[])Enum.GetValues(typeof(HomeEdge)))
                {
                    var turns = Enumerable.Range(1, mission.TurnLimit).Where(turn => mission.CanExit(side, edge, turn)).ToArray();
                    if (turns.Length != 0) lines.Add($"Exit via the {EdgeName(edge)} · turns {turns[0]}–{turns[^1]} · reserve 2″ MV");
                }
                foreach (var objective in mission.Objectives.Where(item => item.Side == side && !item.Hidden))
                    lines.Add($"{objective.Vp} VP{(objective.Repeatable ? " each" : "")} · {objective.Name}" +
                        (objective.Deadline > 0 ? $" · by turn {objective.Deadline}" : ""));
                lines.Add("");
            }
            if (mission.Kind is MissionKind.Pursuit or MissionKind.Retreat) lines.Add("Both forces enter from the pursuer’s edge on staggered turns.");
            if (mission.Kind == MissionKind.Pursuit) lines.Add("At least half of the defender’s opening PV needs MV of 16″ or less.");
            if (mission.Kind is MissionKind.Recon or MissionKind.Retreat or MissionKind.Strike)
                lines.Add("Scanning takes two turns. LOS, probes and ECM affect eligibility.");
            if (mission.Kind is MissionKind.ObjectiveRaid or MissionKind.Escort or MissionKind.ConvoyInterception)
                lines.Add("Load cargo at a site. Carried cargo reduces ground MV by 2″.");
            if (mission.Duel) lines.Add("Battlefield support is unavailable. The surviving side wins.");
            else if (mission.Kind is MissionKind.Defend or MissionKind.MeetingEngagement or MissionKind.ObjectiveRaid or MissionKind.Recon or MissionKind.Strike)
                lines.Add("Check each force’s support reservations for restrictions before deployment.");
            if (timing.Count > 0)
            {
                lines.Add("\n<color=#D4A34F>Unopposed route forecast</color>");
                lines.AddRange(timing);
            }
            var text = HudWidgets.Label(content, "Mission briefing text", string.Join("\n", lines), 15);
            text.alignment = TMPro.TextAlignmentOptions.TopLeft;
            float textHeight = text.GetPreferredValues(w - left - 30, 0).y + 10;
            HudWidgets.Place(text.rectTransform, 0, 0, w - left - 30, textHeight);
            content.sizeDelta = new Vector2(0, Mathf.Max(textHeight, h - 105));
            Put(HudWidgets.Button(view, "Close mission briefing", "Return", ClosePopup), w - 218, h - 48, 92, touch);
            if (confirmLaunch)
            {
                var launch = HudWidgets.Button(view, "Deploy mission", "Deploy", () => StartPreparedBattle(setup), HudWidgets.Amber);
                launch.interactable = issue == null;
                Put(launch, w - 116, h - 48, 104, touch);
            }

            static string EdgeName(HomeEdge edge) => edge switch
            {
                HomeEdge.LowColumn => "west edge",
                HomeEdge.HighColumn => "east edge",
                HomeEdge.LowRow => "south edge",
                _ => "north edge"
            };
        }
    }
}
