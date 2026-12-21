using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private RectTransform missionResults, missionResultsBody, missionResultsHeader;
        private ScrollRect missionResultsScroll;
        private HudText missionResultsTitle, missionResultsText;
        private RectTransform missionResultsReturn, missionResultsRestart, missionResultsEdit;
        private HudText missionReturnCaption, missionRestartCaption;
        private MissionBattle displayedResults;

        private void ConfigureMissionResults(System.Action restart)
        {
            missionResults = Panel("Mission results");
            HudWidgets.Anchor(missionResults, .5f, .5f);
            missionResultsHeader = HudWidgets.Rect(missionResults, "Mission result title bar");
            HudWidgets.Surface(missionResultsHeader, HudWidgets.Title);
            missionResultsTitle = HudWidgets.Label(missionResultsHeader, "Mission result title", "", 20);
            missionResultsScroll = BrowserList.CreateScroll(missionResults, "Mission result breakdown", out missionResultsBody);
            missionResultsText = HudWidgets.Label(missionResultsBody, "Mission result text", "", 16);
            missionResultsText.alignment = TMPro.TextAlignmentOptions.TopLeft;
            var close = HudWidgets.Button(missionResults, "Close mission results", "Return", () =>
            {
                if (reviewCampaignResult?.Invoke() == true) return;
                if (hasTacticalResults?.Invoke() == true) returnTacticalMenu?.Invoke();
                else HideBattleEnd();
            });
            var rematch = HudWidgets.Button(missionResults, "Restart mission", "Restart", restart);
            missionReturnCaption = close.GetComponentInChildren<HudText>();
            missionRestartCaption = rematch.GetComponentInChildren<HudText>();
            missionResultsReturn = (RectTransform)close.transform;
            missionResultsRestart = (RectTransform)rematch.transform;
            missionResultsEdit = (RectTransform)HudWidgets.Button(missionResults, "Edit battle setup", "Edit Setup",
                () => editTacticalResult?.Invoke()).transform;
        }

        private void ShowMissionResults(MissionBattle mission, string outcome)
        {
            if (displayedResults != mission)
            {
                displayedResults = mission;
                missionResultsTitle.text = $"{mission.Definition.Title} · {outcome} · Turn {turn.Number}";
                var lines = new List<string>();
                foreach (var side in new[] { Team.Allied, Team.Enemy })
                {
                    var units = mission.Results.Where(item => item.Unit.Team == side).ToArray();
                    string force = ArmyBuilderView.SideName(side);
                    lines.Add($"<color=#D4A34F>{force} · {mission.Score(side)} VP</color>");
                    foreach (var objective in mission.FinalObjectives().Where(item => item.Side == side))
                        lines.Add($"{objective.Score} VP · {objective.Status} · {objective.Label} ({objective.Progress}/{objective.Required})");
                    lines.Add($"Casualties {units.Count(item => item.Departure is MissionDeparture.Destroyed or MissionDeparture.Captured)} · " +
                        $"Crippled {units.Count(item => item.Crippled)} · Cargo extracted {mission.ExtractedCargo(side)}");
                    lines.Add("Extracted units · " + Names(units, item => item.Departure == MissionDeparture.Extracted));
                    lines.Add("Withdrew · " + Names(units, item => item.Departure is MissionDeparture.Withdrawn or MissionDeparture.ForcedWithdrawal));
                    lines.Add("Potential salvage · " + Names(units, item => item.SalvageCandidate));
                    lines.Add("");
                }
                missionResultsText.text = string.Join("\n", lines);
                missionResultsScroll.verticalNormalizedPosition = 1;
            }
            float w = Mathf.Min(690, canvasRect.rect.width - 24), h = Mathf.Min(510, canvasRect.rect.height - 24);
            missionResults.sizeDelta = new Vector2(w, h);
            HudWidgets.Place(missionResultsHeader, 0, 0, w, 42);
            HudWidgets.Place(missionResultsTitle.rectTransform, 10, 0, w - 20, 42);
            HudWidgets.Place((RectTransform)missionResultsScroll.transform, 12, 48, w - 24, h - 104);
            float textHeight = missionResultsText.GetPreferredValues(w - 42, 0).y + 8;
            HudWidgets.Place(missionResultsText.rectTransform, 0, 0, w - 42, textHeight);
            missionResultsBody.sizeDelta = new Vector2(0, Mathf.Max(textHeight, h - 104));
            bool campaign = campaignBattleActive?.Invoke() == true;
            bool tactical = !campaign && hasTacticalResults?.Invoke() == true;
            missionReturnCaption.text = campaign ? "Review campaign result" : tactical ? "Return to Menu" : "Return";
            missionResultsRestart.gameObject.SetActive(!campaign);
            missionRestartCaption.text = tactical ? "Rematch" : "Restart";
            missionResultsEdit.gameObject.SetActive(tactical);
            HudWidgets.Place(missionResultsReturn, w - (campaign ? 220 : tactical ? 368 : 224), h - 49, campaign ? 210 : tactical ? 148 : 100, 40);
            HudWidgets.Place(missionResultsEdit, w - 216, h - 49, 96, 40);
            HudWidgets.Place(missionResultsRestart, w - 116, h - 49, 104, 40);
            missionResults.gameObject.SetActive(true);

            static string Names(MissionUnitResult[] units, System.Func<MissionUnitResult, bool> include)
            {
                var names = units.Where(include).Select(entry => entry.Unit.Definition.DisplayName).ToArray();
                return names.Length == 0 ? "None" : string.Join(", ", names);
            }
        }
    }
}
