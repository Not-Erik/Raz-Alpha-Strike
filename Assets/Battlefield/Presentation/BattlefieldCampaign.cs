using System;
using System.Linq;
using UnityEngine.UI;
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
        private CampaignEdgeRequest campaignEdgeRequest;
        private CampaignEdgeRequest displayedCampaignEdge;
        private string campaignResultError;
        private bool campaignResultWritten;

        private sealed class CampaignEdgeRequest
        {
            internal readonly CombatReaction Reaction;
            internal readonly TaskCompletionSource<(int, int)> Response = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal CampaignEdgeRequest(CombatReaction reaction) => Reaction = reaction;
        }

        private (int, int) RequestCampaignEdge(CombatReaction reaction, CancellationToken token)
        {
            var request = new CampaignEdgeRequest(reaction);
            Volatile.Write(ref campaignEdgeRequest, request);
            try
            {
                request.Response.Task.Wait(token);
                return request.Response.Task.Result;
            }
            finally { Volatile.Write(ref campaignEdgeRequest, null); }
        }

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
                    run.CampaignEdgeDecision = reaction => RequestCampaignEdge(reaction, token);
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
                hud.ShowCampaignAuto(() => campaignCancel?.Cancel(), (choice, roll) => displayedCampaignEdge?.Response.TrySetResult((choice, roll)));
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
            if (campaignAutomation != null)
            {
                var request = Volatile.Read(ref campaignEdgeRequest);
                if (request != displayedCampaignEdge)
                {
                    displayedCampaignEdge = request;
                    hud.ShowCampaignEdgeDecision(request?.Reaction);
                }
            }
            if (campaignAutomation is { IsCompleted: true } finished)
            {
                campaignAutomation = null;
                campaignCancel.Dispose();
                campaignCancel = null;
                displayedCampaignEdge = null;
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
        private RectTransform campaignEdgeDialog;
        private Action<int, int> respondCampaignEdge;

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

        internal void ShowCampaignAuto(Action cancel, Action<int, int> respond)
        {
            respondCampaignEdge = respond;
            campaignAutoOverlay = HudWidgets.Rect(canvasRect, "Campaign auto-resolve");
            HudWidgets.Fill(campaignAutoOverlay);
            HudWidgets.Surface(campaignAutoOverlay, new Color(.07f, .08f, .10f, .92f));
            var dialog = HudWidgets.Rect(campaignAutoOverlay, "Auto-resolve status");
            HudWidgets.Anchor(dialog, .5f, .5f);
            HudWidgets.Place(dialog, 0, 0, 440, 205);
            HudWidgets.Surface(dialog, HudWidgets.Graphite);
            HudWidgets.Place(HudWidgets.Label(dialog, "Resolving campaign battle", "Resolving campaign battle…", 18).rectTransform, 10, 8, 415, 34);
            HudWidgets.Place((RectTransform)HudWidgets.Button(dialog, "Cancel campaign auto-resolve", "Cancel battle", cancel).transform, 10, 153, 135, 40);
            campaignEdgeDialog = HudWidgets.Rect(dialog, "Auto-resolve Edge decision");
            HudWidgets.Place(campaignEdgeDialog, 10, 43, 420, 108);
        }

        internal void ShowCampaignEdgeDecision(CombatReaction reaction)
        {
            if (campaignEdgeDialog == null) return;
            foreach (Transform child in campaignEdgeDialog)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            if (reaction == null) return;
            int index = reaction.IsFacingEdge ? (int)reaction.Unit.Facing : 0;
            var notice = HudWidgets.Label(campaignEdgeDialog, "Edge opportunity", "", 15);
            Button spend = null;
            HudWidgets.Place(notice.rectTransform, 0, 0, 420, 58);
            void Refresh()
            {
                string evidence = reaction.CriticalRoll;
                if (reaction.EligibleRolls != null)
                {
                    var dice = reaction.Rolls[reaction.EligibleRolls[index]];
                    evidence = $"{dice.First}+{dice.Second} vs {dice.TargetNumber}";
                }
                else if (reaction.Rolls.Count > 0 && reaction.Kind == CombatReactionKind.EdgeSplitPatient)
                    evidence += "\n" + string.Join(" · ", reaction.Rolls.Select(dice => $"{dice.First}+{dice.Second} vs {dice.TargetNumber}"));
                if (reaction.IsFacingEdge)
                {
                    evidence += $" · {(HexDirection)index}";
                    if (spend != null) spend.interactable = index != (int)reaction.Unit.Facing;
                }
                notice.text = $"{reaction.Unit.Definition.DisplayName} · {EdgeReactionTitle(reaction.Kind)}\n{evidence} · {reaction.Available} Edge remaining";
            }
            Refresh();
            HudWidgets.Place((RectTransform)HudWidgets.Button(campaignEdgeDialog, "Pass Edge", "Pass", () => respondCampaignEdge(0, 0)).transform, 0, 60, 100, 40);
            spend = HudWidgets.Button(campaignEdgeDialog, "Spend Edge", $"Spend {reaction.EdgeCost} Edge", () =>
                respondCampaignEdge(reaction.EdgeCost, reaction.IsFacingEdge ? index : reaction.EligibleRolls?[index] ?? 0), HudWidgets.Amber);
            HudWidgets.Place((RectTransform)spend.transform, 107, 60, 140, 40);
            Refresh();
            if (reaction.IsFacingEdge || reaction.EligibleRolls?.Length > 1)
                HudWidgets.Place((RectTransform)HudWidgets.Button(campaignEdgeDialog, "Next Edge choice", reaction.IsFacingEdge ? "Next facing" : "Next roll", () =>
                { index = (index + 1) % (reaction.IsFacingEdge ? 6 : reaction.EligibleRolls.Length); Refresh(); }).transform, 254, 60, 116, 40);
            else if (reaction.Kind == CombatReactionKind.EdgeCoolant && reaction.Available > 1)
                HudWidgets.Place((RectTransform)HudWidgets.Button(campaignEdgeDialog, "Spend two Edge", "Spend 2 Edge", () =>
                    respondCampaignEdge(2, 0)).transform, 254, 60, 140, 40);
        }

        internal void CloseCampaignAuto()
        {
            if (campaignAutoOverlay == null) return;
            campaignAutoOverlay.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(campaignAutoOverlay.gameObject);
            campaignAutoOverlay = null;
            campaignEdgeDialog = null;
            respondCampaignEdge = null;
        }
    }
}
