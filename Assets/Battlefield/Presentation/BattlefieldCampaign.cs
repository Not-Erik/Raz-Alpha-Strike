using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private CampaignBattleWorkspace campaignBattle;
        private Task<CampaignBattleReport> campaignAutomation;
        private CancellationTokenSource campaignCancel;
        private string campaignResultError;
        private bool campaignResultWritten;

        private string BeginCampaignBattle(CampaignBattleWorkspace workspace, ArmyBattleSetup setup, bool auto)
        {
            if (animation.Busy || campaignBattle != null) return "Finish the current battlefield activity first.";
            try
            {
                workspace.EnsureCurrent();
                var entry = workspace.Load();
                if (workspace.Result(entry) != null) return "This track already has a result to review.";
                BattleResume resumed = entry == null ? null : DecodeBattle(entry);
                if (resumed == null && setup == null) return "A new battle needs an approved briefing.";
                setup = resumed?.Setup ?? setup;
                campaignBattle = workspace;
                campaignResultError = null;
                campaignResultWritten = false;
                if (!auto)
                {
                    if (resumed == null && !StartArmyBattle(setup))
                        throw new InvalidOperationException("Could not launch the prepared battlefield.");
                    if (resumed != null) ReturnToSavedBattle(resumed);
                    string error = SaveCampaignCheckpoint();
                    if (error != null) hud.RecordEvent("Campaign checkpoint · " + error);
                    return null;
                }

                campaignCancel = new CancellationTokenSource();
                var token = campaignCancel.Token;
                var allied = setup.Force(Team.Allied);
                var enemy = setup.Force(Team.Enemy);
                var configuration = setup.Rules.Value;
                var weights = movementAiSettings.weights;
                var combatWeights = configuredCombatWeights;
                var heatWeights = heatRiskWeights;
                var supportWeights = combinedArmsWeights;
                var objectiveWeights = missionAiWeights;
                campaignAutomation = Task.Run(() =>
                {
                    var run = resumed == null
                        ? AutomatedBattleFactory.Create(setup.BoardSize, setup.Mission, allied.ForSimulation(), enemy.ForSimulation(), workspace.Seed,
                            setup.Automation.Allied, setup.Automation.Enemy, configuration.Attack ?? AttackMethod.Standard, configuration.Ammo ?? true, configuration.Pilots ?? true,
                            configuration.Support ?? true, configuration.Options ?? OptionalBattleRules.All, configuration.Environment ?? true, movement: weights, combat: combatWeights,
                            heat: heatWeights, special: supportWeights, objectives: objectiveWeights, generated: setup.Generated, edited: setup.Edited,
                            campaignWeather: setup.CampaignWeather, fireRules: configuration.Fire ?? true)
                        : new AutomatedBattle(resumed.Turn, workspace.Seed, setup.Automation.Allied, setup.Automation.Enemy,
                            movement: weights, combat: combatWeights, heat: heatWeights, special: supportWeights, mission: objectiveWeights);
                    while (run.Status == AutomatedBattleStatus.Running)
                    {
                        token.ThrowIfCancellationRequested();
                        run.Step();
                    }
                    token.ThrowIfCancellationRequested();
                    if (run.Status != AutomatedBattleStatus.Completed || run.Turn.Conclusion == BattleConclusion.Ongoing)
                        throw new InvalidOperationException($"AI stopped with {run.Status}; the campaign was not settled.");
                    return workspace.Complete(run.Turn, allied);
                }, token);
                hud.ShowCampaignAuto(() => campaignCancel?.Cancel());
                return null;
            }
            catch (Exception issue) when (CheckpointError(issue))
            {
                campaignBattle = null;
                return issue.Message;
            }
        }

        private string SaveCampaignCheckpoint() => campaignBattle == null ? "No campaign battle is running." :
            CheckpointIssue() ?? SaveBattleCheckpoint(null, null, campaignBattle);

        private bool CampaignCheckpointControls()
        {
            if (campaignBattle == null) return false;
            if (campaignAutomation != null) return true;
            hud.DrawCampaignBattleButtons(SaveCampaignCheckpoint, SaveAndReturnCampaign);
            return true;
        }

        private void SaveAndReturnCampaign()
        {
            if (units?.Turn is { Conclusion: not BattleConclusion.Ongoing }) { ReviewCampaignResult(); return; }
            string issue = SaveCampaignCheckpoint();
            if (issue != null) { hud.ShowHint(issue); return; }
            ReturnCampaignTrack();
        }

        private void TickCampaignBattle()
        {
            if (campaignBattle == null) return;
            if (campaignAutomation is { IsCompleted: true } finished)
            {
                campaignAutomation = null;
                campaignCancel.Dispose();
                campaignCancel = null;
                hud.CloseCampaignAuto();
                var issue = finished.Exception?.GetBaseException().Message;
                ReturnCampaignTrack(issue ?? (finished.IsCanceled ? "Auto-resolve was canceled. The track remains open." : null));
                return;
            }
            if (campaignAutomation == null && !campaignResultWritten && campaignResultError == null &&
                units?.Turn is { Conclusion: not BattleConclusion.Ongoing }) PersistCampaignResult();
        }

        private bool PersistCampaignResult()
        {
            try
            {
                if (!campaignResultWritten)
                    campaignBattle.Complete(units.Turn, constructedBattle.Force(Team.Allied));
                campaignResultWritten = true;
                return true;
            }
            catch (Exception issue) when (CheckpointError(issue))
            {
                if (campaignResultError != issue.Message) hud.RecordEvent("Campaign result save failed · " + issue.Message);
                campaignResultError = issue.Message;
                return false;
            }
        }

        private bool ReviewCampaignResult()
        {
            if (campaignBattle == null) return false;
            if (animation.Busy || units?.Turn == null || units.Turn.Conclusion == BattleConclusion.Ongoing) return true;
            if (PersistCampaignResult()) ReturnCampaignTrack();
            else hud.ShowHint(campaignResultError);
            return true;
        }

        private void ReturnCampaignTrack(string message = null)
        {
            var workspace = campaignBattle;
            campaignBattle = null;
            hud.HideBattleEnd();
            ShowMap(MapSize.Small, 0);
            hud.ReturnToCampaignContracts(workspace, message);
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> startCampaignBattle;
        private Func<bool> drawCampaignCheckpoint, reviewCampaignResult, campaignBattleActive;
        private RectTransform campaignAutoOverlay;

        internal void ConfigureCampaignBattle(Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launch,
            Func<bool> checkpoint, Func<bool> results, Func<bool> active) =>
            (startCampaignBattle, drawCampaignCheckpoint, reviewCampaignResult, campaignBattleActive) = (launch, checkpoint, results, active);

        private string LaunchCampaignTrack(CampaignBattleWorkspace workspace, ArmyBattleSetup setup, bool auto)
        {
            if (startCampaignBattle == null) return "The campaign battle adapter is unavailable.";
            string error = startCampaignBattle(workspace, setup, auto);
            if (error == null)
            {
                strategicMap?.Close();
                SetDrawer(Drawer.None);
                if (campaignAutoOverlay != null) campaignAutoOverlay.SetAsLastSibling();
            }
            return error;
        }

        internal void ReturnToCampaignContracts(CampaignBattleWorkspace workspace, string message)
        {
            campaignStore = workspace.Campaign;
            OpenStrategicMap(workspace.State(), Task.FromResult(workspace.Atlas));
            strategicMap?.Tick(false);
            strategicMap?.OpenContracts();
            if (message != null) ShowHint(message);
        }

        internal void DrawCampaignBattleButtons(Func<string> save, Action leave)
        {
            AddButton("Save campaign battle", "Save campaign battle", () => ShowHint(save() ?? "Campaign checkpoint saved."));
            drawerCursor += touch + 4;
            AddButton("Save and return to contracts", "Save and return to contracts", leave);
            drawerCursor += touch + 4;
        }

        internal void ShowCampaignAuto(Action cancel)
        {
            campaignAutoOverlay = HudWidgets.Rect(canvasRect, "Campaign auto-resolve");
            HudWidgets.Fill(campaignAutoOverlay);
            HudWidgets.Surface(campaignAutoOverlay, new Color(.07f, .08f, .10f, .92f));
            var dialog = HudWidgets.Rect(campaignAutoOverlay, "Auto-resolve status");
            HudWidgets.Anchor(dialog, .5f, .5f);
            HudWidgets.Place(dialog, 0, 0, 380, 105);
            HudWidgets.Surface(dialog, HudWidgets.Graphite);
            HudWidgets.Place(HudWidgets.Label(dialog, "Resolving campaign battle", "Resolving campaign battle…", 18).rectTransform, 10, 8, 355, 34);
            HudWidgets.Place((RectTransform)HudWidgets.Button(dialog, "Cancel campaign auto-resolve", "Cancel", cancel).transform, 10, 48, 110, 40);
        }

        internal void CloseCampaignAuto()
        {
            if (campaignAutoOverlay == null) return;
            campaignAutoOverlay.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(campaignAutoOverlay.gameObject);
            campaignAutoOverlay = null;
        }
    }
}
