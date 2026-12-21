using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class BattleResume
    {
        internal BattleTurn Turn;
        internal AutomatedBattle Playback;
        internal MissionCoordinator Coordinator;
        internal UnitState[] EvaluatedTag, EvaluatedSupport;
        internal MapDocument VisualMap;
        internal ArmyBattleSetup Setup;
        internal BattlefieldFixture Fixture;
        internal CombatHistoryEntry[] History;
        internal bool MovementAi, CombatAi;
        internal int AiPausedTurn, SupportRound;
    }

    public sealed partial class BattlefieldView
    {
        private const string AutosaveName = "Autosave";
        private BattleSaveStore battleSaves;
        private BattleTurn autosaveBattle;
        private int autosaveTurn;
        private bool autosavesEnabled;

        private void ConfigureBattleSaves()
        {
            battleSaves = new BattleSaveStore(Path.Combine(Application.persistentDataPath, "Battles"));
            autosavesEnabled = PlayerPrefs.GetInt("AlphaStrike.BattleAutosave", 1) != 0;
            hud.ConfigureBattleSaves(battleSaves, CheckpointIssue, SaveBattle, LoadBattle, () => autosavesEnabled,
                () =>
                {
                    autosavesEnabled = !autosavesEnabled;
                    PlayerPrefs.SetInt("AlphaStrike.BattleAutosave", autosavesEnabled ? 1 : 0);
                    PlayerPrefs.Save();
                });
        }

        private string CheckpointIssue()
        {
            if (fixture is not (BattlefieldFixture.ConstructedArmy or BattlefieldFixture.Mission) || editingPreview || headlessTask != null ||
                (fixture == BattlefieldFixture.ConstructedArmy ? constructedBattle : missionFixture) == null)
                return "Start a Skirmish, Sandbox or mission battle to save.";
            if (animation.Busy || movement.IsAiming || movement.ContactPending || movement.Plan?.LockedCost > 0 || aimBsp)
                return "Finish or cancel the current action before saving.";
            return units?.Turn.CanCheckpoint == true ? null : "Wait for the current reaction, dismount or effects to finish.";
        }

        private string SaveBattle(string name, string previous)
        {
            if (CheckpointIssue() is string error) return error;
            if (campaignBattle != null) return SaveCampaignCheckpoint();
            return SaveBattleCheckpoint(name, previous, null);
        }

        private string SaveBattleCheckpoint(string name, string previous, CampaignBattleWorkspace workspace)
        {
            try
            {
                var turn = units.Turn;
                var setup = fixture == BattlefieldFixture.ConstructedArmy ? constructedBattle : missionFixture;
                var board = editedBoard?.Copy() ?? MapDocument.Capture(map, generatedBoard?.RoadPorts ??
                    streetLayout.ToDictionary(pair => pair.Key, pair => pair.Value.Ports));
                if (editedBoard == null && generatedBoard != null) AddGeneratedAssets(board, generatedBoard);
                var graph = BattleCheckpointCodec.Capture(turn, visualAutomation, missionAiBattle == turn ? missionAi : null,
                    supportBattle == turn ? evaluatedTag.ToArray() : Array.Empty<UnitState>(),
                    supportBattle == turn ? evaluatedSupport.ToArray() : Array.Empty<UnitState>(), board,
                    setup.Force(Team.Allied), setup.Force(Team.Enemy), setup.Edited, setup.Generated);
                var settings = setup.Automation;
                var file = new JObject
                {
                    ["graph"] = graph, ["fixture"] = fixture.ToString(), ["mode"] = setup.Mode.ToString(),
                    ["playback"] = settings.Mode.ToString(), ["seed"] = settings.BattleSeed,
                    ["allied"] = settings.Allied.ToString(), ["enemy"] = settings.Enemy.ToString(),
                    ["alliedAi"] = settings.AlliedAi, ["enemyAi"] = settings.EnemyAi,
                    ["movementAi"] = enableEnemyMovement, ["combatAi"] = enableEnemyCombat,
                    ["aiPausedTurn"] = aiPausedBattle == turn ? aiPausedTurn : 0,
                    ["supportRound"] = supportBattle == turn ? supportRound : 0,
                    ["environment"] = turn.CheckpointMap.Environment?.Enabled ?? nextEnvironmentEnabled,
                    ["fire"] = turn.CheckpointMap.Environment?.FireRules ?? nextFireEnabled,
                    ["scenario"] = setup.Scenario == null ? null : JObject.Parse(setup.Scenario.Encode()),
                    ["history"] = new JArray(hud.CheckpointHistory().Select(entry => new JArray(entry.Full, entry.Compact)))
                };
                if (workspace == null) battleSaves.Save(name, file, previous);
                else workspace.Checkpoint(file);
                return null;
            }
            catch (Exception failure) when (CheckpointError(failure)) { return failure.Message; }
        }

        private string LoadBattle(string name)
        {
            if (animation.Busy || editingPreview || headlessTask is { IsCompleted: false })
                return "Wait for the current activity to finish before loading a battle.";
            BattleResume saved;
            try { saved = DecodeBattle(battleSaves.Load(name)); }
            catch (Exception failure) when (CheckpointError(failure)) { return failure.Message; }

            ReturnToSavedBattle(saved);
            return null;
        }

        private void ReturnToSavedBattle(BattleResume saved)
        {
            if (saved.Fixture == BattlefieldFixture.ConstructedArmy)
            {
                constructedBattle = saved.Setup;
                constructedRules = (saved.Turn.Method, saved.Turn.AlternateAmmunitionEnabled, saved.Turn.PilotAbilitiesEnabled,
                    saved.Turn.BattlefieldSupportEnabled, saved.Turn.CheckpointMap.OptionalRules);
            }
            else missionFixture = saved.Setup;
            ShowMap(saved.VisualMap.Size, 0, scenario: saved.Fixture, resumed: saved);
            autosaveBattle = saved.Turn;
            autosaveTurn = saved.Turn.Number;
            bool missingModel = saved.Turn.CheckpointUnits.Any(unit => unit.Definition.VisualAsset is string id &&
                MechGameplayVisuals.AssetIdFor(unit.Definition) != id);
            if (missingModel) hud.RecordEvent("Battle loaded. Some models were replaced with available visuals.");
        }

        private BattleResume DecodeBattle(JObject file)
        {
            var selected = Enum.Parse<BattlefieldFixture>((string)file["fixture"]);
            if (selected is not (BattlefieldFixture.ConstructedArmy or BattlefieldFixture.Mission))
                throw new InvalidDataException("Unsupported saved battlefield.");
            var values = BattleCheckpointCodec.Restore(file["graph"] as JObject, typeof(BattleTurn), typeof(AutomatedBattle),
                typeof(MissionCoordinator), typeof(UnitState[]), typeof(UnitState[]), typeof(MapDocument), typeof(ArmyBattleForce),
                typeof(ArmyBattleForce), typeof(MapDocument), typeof(ProceduralBoard));
            var turn = (BattleTurn)values[0];
            var automation = (AutomatedBattle)values[1];
            var board = (MapDocument)values[5];
            if (turn == null || automation != null && !ReferenceEquals(automation.Turn, turn) || board == null)
                throw new InvalidDataException("The snapshot lacks a battle or battlefield.");
            turn.ReconnectCheckpoint();
            if ((int)board.Size != turn.CheckpointMap.Width ||
                turn.CheckpointMap.Count != turn.CheckpointMap.Width * turn.CheckpointMap.Height ||
                turn.CheckpointUnits.Any(unit => unit.Definition.Profile?.SupportsGroundBattle != true))
                throw new InvalidDataException("The checkpoint contains an incompatible map or unit.");
            mapLibrary ??= new MapLibrary(Path.Combine(Application.persistentDataPath, "Maps"), terrains.Keys);
            mapLibrary.Check(board);
            for (int i = 0; i < board.cells.Length; i++)
                if (!terrains.ContainsKey(turn.CheckpointMap[board.HexAt(i)].TerrainId))
                    throw new InvalidDataException("A saved terrain definition is unavailable.");
            var settings = new ArmyAutomation(Enum.Parse<ArmyPlayback>((string)file["playback"]),
                Enum.Parse<AiDifficulty>((string)file["allied"]), Enum.Parse<AiDifficulty>((string)file["enemy"]),
                (uint)file["seed"], 1, (bool)file["alliedAi"], (bool)file["enemyAi"]);
            var rules = new ArmyBuilderView.RuleState(turn.Method, turn.AlternateAmmunitionEnabled, turn.PilotAbilitiesEnabled,
                turn.BattlefieldSupportEnabled, (bool)file["environment"], (bool)file["fire"], turn.CheckpointMap.OptionalRules);
            var scenario = file["scenario"] is JObject source
                ? Newtonsoft.Json.JsonConvert.DeserializeObject<ScenarioFile>(source.ToString(), ScenarioFile.Format) : null;
            if (scenario != null) scenario.Validate(mapLibrary);
            var setup = new ArmyBattleSetup((ArmyBattleForce)values[6], (ArmyBattleForce)values[7], turn.Mission?.Definition, board.Size, settings)
            {
                Mode = Enum.Parse<TacticalMode>((string)file["mode"]), Rules = rules,
                Edited = (MapDocument)values[8], Generated = (ProceduralBoard)values[9], Scenario = scenario
            };
            return new BattleResume
            {
                Turn = turn, Playback = automation, Coordinator = (MissionCoordinator)values[2],
                EvaluatedTag = (UnitState[])values[3], EvaluatedSupport = (UnitState[])values[4], VisualMap = board,
                Setup = setup, Fixture = selected, MovementAi = (bool)file["movementAi"], CombatAi = (bool)file["combatAi"],
                AiPausedTurn = (int)file["aiPausedTurn"], SupportRound = (int)file["supportRound"],
                History = ((JArray)file["history"]).Select(row => new CombatHistoryEntry((string)row[0], (string)row[1])).ToArray()
            };
        }

        private static bool CheckpointError(Exception error) => ArmyLibrary.FileError(error) ||
            error is InvalidOperationException or NullReferenceException or InvalidCastException or IndexOutOfRangeException or
                FormatException or TargetInvocationException or System.Runtime.Serialization.SerializationException or OverflowException;

        private void TickBattleAutosave()
        {
            if (!autosavesEnabled || units?.Turn == null || CheckpointIssue() != null) return;
            var turn = units.Turn;
            if (autosaveBattle == turn && autosaveTurn == turn.Number) return;
            autosaveBattle = turn;
            autosaveTurn = turn.Number;
            try
            {
                if ((campaignBattle == null ? SaveBattle(AutosaveName, battleSaves.Revision(AutosaveName)) : SaveCampaignCheckpoint()) is string error)
                    Debug.LogWarning("Battle autosave failed: " + error);
            }
            catch (Exception failure) when (CheckpointError(failure))
            { Debug.LogWarning("Battle autosave failed: " + failure.Message); }
        }

        private void ResumeBattle(BattleResume saved)
        {
            enableEnemyMovement = saved.MovementAi;
            enableEnemyCombat = saved.CombatAi;
            aiPausedBattle = saved.AiPausedTurn == 0 ? null : saved.Turn;
            aiPausedTurn = saved.AiPausedTurn;
            supportBattle = saved.Turn;
            supportRound = saved.SupportRound;
            evaluatedTag.Clear();
            evaluatedTag.UnionWith(saved.EvaluatedTag);
            evaluatedSupport.Clear();
            evaluatedSupport.UnionWith(saved.EvaluatedSupport);
            missionAi = saved.Coordinator;
            missionAiBattle = missionAi == null ? null : saved.Turn;
            missionAiTeam = AiSide;
            missionAi?.ReconnectCheckpoint(PersonalityFor, units.MissionGroupFor);
            hud.ResumeHistory(saved.History);
            if (saved.Playback != null)
            {
                previousAutomationSpeed = animation.Speed;
                animation.Speed = saved.Setup.Automation.Mode == ArmyPlayback.Accelerated ? PlaybackSpeed.Quadruple : PlaybackSpeed.Normal;
                units.SetHeatPlayback(animation.Speed);
                visualAutomation = saved.Playback;
                visualAutomation.ReconnectCheckpoint(PersonalityFor, units.MissionGroupFor, AnimateAutomatedMove);
                visualAutomation.Decision += message => hud.RecordEvent("AI: " + message);
                automationOutput = AutomationPath("Resumed");
                automationReported = false;
            }
        }
    }

    internal sealed partial class PrototypeHud
    {
        private BattleSaveStore battleSaves;
        private Func<string> battleSaveIssue;
        private Func<string, string, string> saveBattle;
        private Func<string, string> loadBattle;
        private Func<bool> autosaves;
        private Action toggleAutosaves;
        private string battleSlotName = "Battle";
        private string battleSaveStatus;
        private Action saveConfirmation;

        internal void ConfigureBattleSaves(BattleSaveStore store, Func<string> issue, Func<string, string, string> save,
            Func<string, string> load, Func<bool> autosave, Action toggle)
        {
            battleSaves = store;
            battleSaveIssue = issue;
            saveBattle = save;
            loadBattle = load;
            autosaves = autosave;
            toggleAutosaves = toggle;
        }

        internal CombatHistoryEntry[] CheckpointHistory() => events.Skip(Math.Max(0, events.Count - 256)).ToArray();

        internal void ResumeHistory(IEnumerable<CombatHistoryEntry> history)
        {
            foreach (var entry in history) RecordHistory(entry);
        }

        private void DrawBattleSaveEntries()
        {
            if (battleSaves == null) return;
            if (drawCampaignCheckpoint?.Invoke() == true) return;
            var latest = ReadSaves().FirstOrDefault();
            AddButton("Continue", "Continue", () =>
            {
                var error = loadBattle(latest.Name);
                if (error == null) SetDrawer(Drawer.None);
                else { battleSaveStatus = error; SetDrawer(Drawer.BattleSaves); }
            }).interactable = latest.Name != null;
            drawerCursor += touch + 4;
            AddButton("Battle saves", "Battle saves", () => SetDrawer(Drawer.BattleSaves));
            drawerCursor += touch + 4;
        }

        private void DrawBattleSaves()
        {
            drawerTitle.text = "Battle saves";
            if (battleSaveStatus != null) Paragraph(battleSaveStatus);
            if (saveConfirmation != null)
            {
                AddButton("Confirm battle save change", "Confirm", () =>
                {
                    var action = saveConfirmation;
                    saveConfirmation = null;
                    TryBattleSave(action);
                }, 0, .5f);
                AddButton("Cancel battle save change", "Cancel", () =>
                { saveConfirmation = null; battleSaveStatus = null; DrawDrawer(); }, .5f, .5f);
                drawerCursor += touch + 4;
                return;
            }
            var issue = battleSaveIssue();
            if (issue != null) Paragraph(issue);
            var input = HudWidgets.Input(drawerContent, "Battle save name", "Save name", name => battleSlotName = name);
            input.SetTextWithoutNotify(battleSlotName);
            input.characterLimit = 96;
            var row = (RectTransform)input.transform;
            drawerRows.Add(row);
            HudWidgets.Place(row, 0, drawerCursor, drawerWidth - 16, touch);
            drawerCursor += touch + 4;
            AddButton("Save battle slot", "Save battle", () => TryBattleSave(() =>
            {
                string name = ArmyFile.CheckedSaveName(battleSlotName);
                if (string.Equals(name, "Autosave", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Choose a manual slot name.");
                string existing = battleSaves.Revision(name);
                if (existing == null) CommitSave(name, null);
                else { battleSaveStatus = $"Overwrite {name}?"; saveConfirmation = () => CommitSave(name, existing); }
            })).interactable = issue == null;
            drawerCursor += touch + 4;
            AddButton("Toggle battle autosave", autosaves() ? "Autosave · On" : "Autosave · Off",
                () => { toggleAutosaves(); DrawDrawer(); });
            drawerCursor += touch + 4;
            foreach (var entry in ReadSaves().Take(128))
            {
                AddButton("Load battle " + entry.Name, entry.Name, () =>
                {
                    var error = loadBattle(entry.Name);
                    if (error == null) { battleSaveStatus = null; SetDrawer(Drawer.None); }
                    else { battleSaveStatus = error; DrawDrawer(); }
                }, 0, .75f);
                AddButton("Delete battle " + entry.Name, "Delete", () => TryBattleSave(() =>
                {
                    string revision = battleSaves.Revision(entry.Name);
                    battleSaveStatus = $"Delete {entry.Name}?";
                    saveConfirmation = () =>
                    {
                        battleSaves.Delete(entry.Name, revision);
                        battleSaveStatus = $"Deleted {entry.Name}.";
                    };
                }), .75f, .25f);
                drawerCursor += touch + 4;
            }
        }

        private void CommitSave(string name, string previous) => battleSaveStatus = saveBattle(name, previous) ?? $"Saved {name}.";

        private BattleSaveStore.Entry[] ReadSaves()
        {
            try { return battleSaves.List(); }
            catch (Exception failure) when (ArmyLibrary.FileError(failure))
            { battleSaveStatus = failure.Message; return Array.Empty<BattleSaveStore.Entry>(); }
        }

        private void TryBattleSave(Action action)
        {
            try { action(); }
            catch (Exception failure) when (ArmyLibrary.FileError(failure)) { battleSaveStatus = failure.Message; }
            DrawDrawer();
        }
    }
}
