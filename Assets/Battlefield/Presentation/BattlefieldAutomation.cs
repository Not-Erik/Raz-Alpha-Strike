using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private AutomatedBattle visualAutomation;
        private AutomatedBatch headlessAutomation;
        private Task headlessTask;
        private string automationOutput;
        private PlaybackSpeed previousAutomationSpeed;
        private bool automationReported;
        private bool AutomatedInput => visualAutomation != null || headlessTask is { IsCompleted: false } || campaignAutomation != null;

        private void BeginVisualAutomation(ArmyAutomation settings)
        {
            previousAutomationSpeed = animation.Speed;
            animation.Speed = settings.Mode == ArmyPlayback.Accelerated ? PlaybackSpeed.Quadruple : PlaybackSpeed.Normal;
            units.SetHeatPlayback(animation.Speed);
            visualAutomation = new AutomatedBattle(units.Turn, settings.BattleSeed, settings.Allied, settings.Enemy,
                personality: PersonalityFor, groups: units.MissionGroupFor, presentMovement: AnimateAutomatedMove,
                movement: movementAiSettings.weights, combat: configuredCombatWeights, heat: heatRiskWeights,
                special: combinedArmsWeights, mission: missionAiWeights);
            visualAutomation.Decision += text => hud.RecordEvent("AI: " + text);
            automationOutput = AutomationPath("Visual");
            automationReported = false;
        }

        private bool AnimateAutomatedMove(UnitState unit, MovementUtilityAi.Order order)
        {
            if (order.Carrier != null) return units.Turn.Embark(order.Plan, order.Carrier, order.Bay);
            return movement.CommitPlan(order.Plan, order.Facing, map, order.Contact, order.Approach, order.MissionAction);
        }

        private void BeginHeadlessAutomation(ArmyBattleSetup setup)
        {
            StopAutomation();
            var settings = setup.Automation;
            var allied = setup.Force(Team.Allied).ForSimulation();
            var enemy = setup.Force(Team.Enemy).ForSimulation();
            var (method, ammunition, abilities, support, optional) = constructedRules;
            bool environment = nextEnvironmentEnabled;
            var personalities = new Dictionary<Guid, MovementPersonality>();
            foreach (var item in movementAiSettings.pilots ?? Array.Empty<PilotPersonality>())
                if (item != null && Guid.TryParse(item.pilotId, out var id) && !personalities.ContainsKey(id) &&
                    Enum.IsDefined(typeof(MovementPersonality), item.personality)) personalities.Add(id, item.personality);
            var fallback = enemyPersonality;
            var movementWeights = movementAiSettings.weights;
            var combatWeights = configuredCombatWeights;
            var heatWeights = heatRiskWeights;
            var specialWeights = combinedArmsWeights;
            var missionWeights = missionAiWeights;
            var batch = new AutomatedBatch(settings.BatchCount, index => AutomatedBattleFactory.Create(
                setup.BoardSize, setup.Mission, allied, enemy, unchecked(settings.BattleSeed + (uint)index),
                settings.Allied, settings.Enemy, method, ammunition, abilities, support, optional, environment,
                personality: unit => unit.Pilot != null && personalities.TryGetValue(unit.Pilot.Id, out var selected)
                    ? selected : fallback,
                movement: movementWeights, combat: combatWeights, heat: heatWeights, special: specialWeights, objectives: missionWeights, generated: setup.Generated, edited: setup.Edited));
            ClearSelection();
            var output = AutomationPath("Batch");
            automationOutput = output;
            automationReported = false;
            headlessAutomation = batch;
            headlessTask = Task.Run(() => batch.Run(output));
            hud.OpenAutomationMenu();
        }

        private void TickAutomation()
        {
            TickCampaignBattle();
            if (visualAutomation is { } run)
            {
                if (run.Status == AutomatedBattleStatus.Running && !hud.HasOpenDrawer)
                {
                    run.Diagnostics = logMovementAi;
                    run.Step();
                    hud.ShowTurn(units.Turn);
                }
                if (run.Status is not (AutomatedBattleStatus.Running or AutomatedBattleStatus.Paused) && !automationReported)
                {
                    ExportVisualAutomation(run);
                    var result = run.Result();
                    hud.RecordEvent(AutomationResultLabel(result));
                    if (result.Conclusion != BattleConclusion.Ongoing) hud.ShowBattleEnd(result.Conclusion);
                    else hud.OpenAutomationMenu();
                }
            }
            if (headlessTask is { IsCompleted: true } && !automationReported)
            {
                automationReported = true;
                if (headlessTask.Exception != null) Debug.LogException(headlessTask.Exception.GetBaseException());
                hud.RefreshAutomationMenu();
            }
        }

        private void ExportVisualAutomation(AutomatedBattle run)
        {
            automationReported = true;
            try { AutomatedBatch.SaveSingle(automationOutput, run); }
            catch (IOException problem) { Debug.LogWarning(problem.Message); }
            catch (UnauthorizedAccessException problem) { Debug.LogWarning(problem.Message); }
        }

        private void StopAutomation()
        {
            if (visualAutomation != null)
            {
                visualAutomation.Terminate();
                if (!automationReported) ExportVisualAutomation(visualAutomation);
                animation.Speed = previousAutomationSpeed;
                visualAutomation = null;
            }
            headlessAutomation?.Terminate();
            headlessAutomation = null;
            headlessTask = null;
            automationReported = false;
        }

        private (string Status, bool Active, bool Paused) AutomationMenu()
        {
            if (visualAutomation is { } run)
                return ($"AI playback · {run.Status}" + (automationReported ? $"\n{AutomationResultLabel(run.Result())}" : ""),
                    run.Status is AutomatedBattleStatus.Running or AutomatedBattleStatus.Paused, run.Status == AutomatedBattleStatus.Paused);
            if (headlessAutomation is not { } batch || headlessTask == null) return (null, false, false);
            string progress = $"Headless AI · {batch.Finished}/{batch.Count}";
            if (headlessTask.IsFaulted) progress += $"\nExport failed: {headlessTask.Exception?.GetBaseException().Message}";
            else if (headlessTask.IsCompleted) progress += (batch.Terminated ? " · Terminated" : " · Finished") +
                $"\n{automationOutput}";
            return (progress, !headlessTask.IsCompleted && !batch.Terminated, batch.Paused);
        }

        private void ToggleAutomationPause()
        {
            if (visualAutomation is { } run)
            {
                if (run.Status == AutomatedBattleStatus.Paused) { run.Resume(); hud.CloseAutomationMenu(); }
                else run.Pause();
            }
            else if (headlessAutomation is { } batch)
            {
                if (batch.Paused) batch.Resume();
                else batch.Pause();
            }
        }

        private void TerminateAutomation()
        {
            visualAutomation?.Terminate();
            headlessAutomation?.Terminate();
        }

        private static string AutomationResultLabel(AutomatedBattleResult result) =>
            $"AI {result.Status} · turn {result.Turns} · VP {result.AlliedVp}–{result.EnemyVp} · {result.Conclusion}";

        private static string AutomationPath(string kind)
        {
            const string workstationReports = @"D:\UnityDev\Reports";
            string directory = Directory.Exists(workstationReports) ? workstationReports :
                Path.Combine(Application.persistentDataPath, "Reports");
            return Path.Combine(directory, $"AlphaStrike_AI_{kind}_{DateTime.UtcNow:yyyyMMdd_HHmmss_ffff}.csv");
        }
    }

    internal sealed partial class PrototypeHud
    {
        private Func<(string Status, bool Active, bool Paused)> automationState;
        private Action toggleAutomationPause, terminateAutomation;

        internal void ConfigureAutomation(Func<(string Status, bool Active, bool Paused)> state, Action toggle, Action terminate)
        {
            automationState = state; toggleAutomationPause = toggle; terminateAutomation = terminate;
        }

        internal void OpenAutomationMenu() => SetDrawer(Drawer.Menu);
        internal void CloseAutomationMenu() => SetDrawer(Drawer.None);
        internal void RefreshAutomationMenu() { if (open == Drawer.Menu) DrawDrawer(); }

        private void DrawAutomationControls()
        {
            if (automationState == null) return;
            var state = automationState();
            if (state.Status == null) return;
            Paragraph(state.Status);
            if (!state.Active) return;
            AddButton("Pause or resume AI", state.Paused ? "Resume AI" : "Pause AI", () =>
            {
                toggleAutomationPause();
                RefreshAutomationMenu();
            }, 0, .48f);
            AddButton("Terminate automated battle", "Terminate", () =>
            {
                terminateAutomation();
                RefreshAutomationMenu();
            }, .5f, .5f);
            drawerCursor += touch + 4;
        }
    }
}
