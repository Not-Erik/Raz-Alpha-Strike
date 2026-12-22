using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        internal const int TacticalPopulationLimit = 48;
        private readonly TacticalMode battleMode;
        private readonly string draftPath;
        private readonly MapLibrary battleMaps;
        private readonly Guid[] draftIds = { Guid.NewGuid(), Guid.NewGuid() };
        private (bool Faction, bool Pv, bool Capacity) sandboxRestrictions = (false, true, false);
        private bool loadedDraft, draftUnreadable;
        private RuleState? storedTacticalRules;
        private Button presetButton, catalogDetails;
        private UnitBrowser catalogView;
        internal Action<TacticalMode> SwitchTacticalPreset;
        internal Action<ScenarioFile, ProceduralBoard> EditCustomScenario;

        internal void OpenCatalogDetails()
        {
            ClosePopup();
            catalogView ??= new UnitBrowser(root, catalog, () => catalogView.Close());
            catalogView.Open(width, height, touch);
        }

        private void PickBattlePreset() => Pick("Battle setup preset", new[]
        {
            ("standard", "Standard · Historical and scale limits"),
            ("custom", "Custom · Configurable restrictions and limits")
        }, battleMode == TacticalMode.Skirmish ? "standard" : "custom", key =>
        {
            var target = key == "standard" ? TacticalMode.Skirmish : TacticalMode.Sandbox;
            if (target == battleMode || SwitchTacticalPreset == null) return;
            CloseSetup(returnToOrigin: false);
            SwitchTacticalPreset(target);
        });

        private bool IsSandboxSetup => battleMode == TacticalMode.Sandbox || scenarioSource?.TacticalMode == TacticalMode.Sandbox;

        private string TacticalPopulationBlock() => battleMode != TacticalMode.Legacy &&
            drafts.Sum(draft => draft.Slots.Count) > TacticalPopulationLimit ?
            $"A battle supports at most {TacticalPopulationLimit} units across both forces." : null;

        private void RefreshTacticalCaption()
        {
            if (battleMode == TacticalMode.Legacy) return;
            mode.interactable = battleMode == TacticalMode.Sandbox;
            scaleButton.interactable = battleMode == TacticalMode.Skirmish;
            Caption(mode, battleMode == TacticalMode.Skirmish ? "Historical restrictions" : "Restrictions");
            budgetPolicy.interactable = true;
            Caption(budgetPolicy, battleMode == TacticalMode.Skirmish ? "Quick Battle" : "Custom scenario");
            RefreshMapCaption();
            RefreshControlCaption();
            Caption(missionButton, selectedMission.HasValue ? MissionTemplates.Title(selectedMission.Value) : "Mission");
            Caption(missionSideButton, $"{missionAttacker} attacks");
        }

        private void PickSandboxRestrictions()
        {
            Pick("Sandbox restrictions", new[] { ("history", Flag("Historical year", battle.Historical)),
                ("faction", Flag("Faction availability", sandboxRestrictions.Faction)), ("pv", Flag("PV limit", sandboxRestrictions.Pv)),
                ("capacity", Flag("Weighted capacity", sandboxRestrictions.Capacity)) }, null, key =>
            {
                switch (key)
                {
                    case "history": battle.Historical = !battle.Historical; break;
                    case "faction": sandboxRestrictions.Faction = !sandboxRestrictions.Faction; break;
                    case "pv": sandboxRestrictions.Pv = !sandboxRestrictions.Pv; break;
                    case "capacity": sandboxRestrictions.Capacity = !sandboxRestrictions.Capacity; break;
                }
                Changed();
                PickSandboxRestrictions();
            });

            static string Flag(string label, bool value) => label + (value ? " · On" : " · Off");
        }

        private void PickSandboxForceLimits(ArmyDraft draft) => Pick("Force limits", new[]
        {
            ("pv", $"PV · {draft.SandboxPvOverride?.ToString() ?? "Shared"}"),
            ("capacity", $"Capacity · {(draft.SandboxCapacityOverride is int units ? ForceScaleDefinition.DisplayCapacity(units) : "Shared")}")
        }, null, key =>
        {
            if (key == "pv")
                EditGroupText("Force PV cap (blank uses shared)", draft.SandboxPvOverride?.ToString() ?? "", value =>
                {
                    if (string.IsNullOrWhiteSpace(value)) draft.SandboxPvOverride = null;
                    else if (TryNumber(value, out int pv) && pv >= 0) draft.SandboxPvOverride = pv;
                    else throw new InvalidDataException("Enter a nonnegative PV cap.");
                    Changed();
                });
            else
                EditGroupText("Force capacity (blank uses shared)", draft.SandboxCapacityOverride is int units ?
                    ForceScaleDefinition.DisplayCapacity(units) : "", value =>
                {
                    if (string.IsNullOrWhiteSpace(value)) draft.SandboxCapacityOverride = null;
                    else if (TryCapacity(value, out int halfUnits)) draft.SandboxCapacityOverride = halfUnits;
                    else throw new InvalidDataException("Enter a capacity in whole or half units.");
                    Changed();
                });
        });

        private void PickTacticalMap()
        {
            Pick("Battle map source", new[] { ("mission", "Handcrafted mission terrain"), ("classic", "Classic battlefield"),
                ("procedural", "Procedural map"), ("saved", "Saved custom map") }, null, key =>
            {
                switch (key)
                {
                    case "mission": Apply(null, false); break;
                    case "classic":
                        var size = ArmyBattleSetup.ResolveSize(drafts[0], drafts.Max(draft => draft.Slots.Count));
                        var classic = MapDocument.Capture(BattlefieldMap.CreateFixture(size));
                        classic.name = $"Classic · {size}";
                        Apply(classic, false);
                        break;
                    case "procedural":
                        Apply(null, true);
                        PickGeneration();
                        break;
                    case "saved":
                        if (battleMaps == null || battleMaps.List() is not { Length: > 0 } maps)
                        { Notify("There are no saved maps."); break; }
                        Pick("Saved maps", maps.Select(name => (name, name)), null, name =>
                        {
                            try { Apply(battleMaps.Read(name).Document, false); }
                            catch (Exception error) when (ArmyLibrary.FileError(error)) { Notify(error.Message); }
                        });
                        break;
                }
            });

            void Apply(MapDocument map, bool procedural)
            {
                useProcedural = procedural;
                UsePlaytestMap(map);
                Changed();
            }
        }

        private ArmyBattleSetup BuildSetup(MissionDefinition mission) => new(drafts[0], drafts[1], mission, automation)
        {
            Edited = playtestMap, Mode = battleMode, Rules = battleMode == TacticalMode.Legacy ? null : CaptureRules?.Invoke()
        };

        private void RequestQuickBattle()
        {
            if (!CanGenerateForce()) return;
            if (drafts.All(draft => draft.Slots.Count == 0)) QuickBattle();
            else Pick("Quick Battle replaces both draft forces", new[] { ("generate", "Generate battle"), ("cancel", "Cancel") },
                null, key => { if (key == "generate") QuickBattle(); });
        }

        private void QuickBattle()
        {
            var templates = MissionTemplates.All.ToList();
            var random = new System.Random(unchecked((int)automation.BattleSeed));
            var ruleState = CaptureRules?.Invoke();
            var config = rules();
            string issue = "No compatible mission.";
            while (templates.Count > 0)
            {
                int index = random.Next(templates.Count);
                var kind = templates[index];
                templates.RemoveAt(index);
                var attacker = (Team)random.Next(2);
                var mission = MissionTemplates.Create(kind, attacker, scale, random.Next());
                var recipe = new MapGenerationSettings(random.Next(), (MapBiome)random.Next(Enum.GetValues(typeof(MapBiome)).Length));
                if (!TryQuickForces(drafts, mission, config, random, out var forces, out issue, mapOverride)) continue;
                var setup = new ArmyBattleSetup(forces[0], forces[1], mission, automation) { Mode = battleMode, Rules = ruleState };
                if ((issue = PrepareMissionMap(setup, out var field, out var sites, recipe)) != null) continue;

                selectedMission = kind;
                missionTurnLimit = null;
                missionAttacker = attacker;
                missionSeed = mission.Seed;
                missionVp.Clear();
                generation = recipe;
                useProcedural = true;
                UsePlaytestMap(null);
                for (int i = 0; i < forces.Length; i++)
                {
                    drafts[i] = forces[i];
                    selection[i] = null;
                    libraryEntries[i] = null;
                    draftIds[i] = Guid.NewGuid();
                }
                Changed();
                OpenMissionBriefing(setup, field, sites, confirmLaunch: true);
                return;
            }
            Notify($"Could not generate Quick Battle within the selected restrictions. {issue}");
        }

        internal static bool TryQuickForces(ArmyDraft[] drafts, MissionDefinition mission, ArmySetupRules config, System.Random random,
            out ArmyDraft[] forces, out string issue, MapSize? size = null)
        {
            forces = new ArmyDraft[2];
            for (int i = 0; i < forces.Length; i++)
            {
                var side = (Team)i;
                var force = drafts[i].NewQuickDraft();
                force.MapOverride = size;
                var settings = MissionForceDefaults(mission, side, force);
                issue = force.Generate(settings, config, random, out var roster, out _, mission, side);
                if (issue != null) return false;
                if (!force.ApplyGeneratedRoster(roster))
                {
                    issue = "Generated roster failed force restrictions.";
                    return false;
                }
                issue = force.Blocks(config).FirstOrDefault();
                if (issue != null) return false;
                forces[i] = force;
            }
            issue = null;
            return true;
        }

        private void OpenCustomScenario()
        {
            if (EditCustomScenario == null || !CanGenerateForce()) return;
            if (MatchBlock() is string blocked) { Notify(blocked); return; }
            try
            {
                var draft = CaptureTacticalDraft();
                var scenario = new ScenarioFile
                {
                    Name = "Sandbox scenario", Template = draft.Mission, Attacker = draft.Attacker, Scale = ForceScale.Custom,
                    Year = draft.Year, Historical = draft.Historical, Turns = draft.Turns ?? 0, LayoutSeed = draft.LayoutSeed,
                    SandboxSharedPv = draft.Budget, SandboxSharedCapacity = draft.Capacity,
                    BattleSeed = draft.BattleSeed, Forces = draft.Forces, AlliedAi = draft.AlliedAi, EnemyAi = draft.EnemyAi,
                    AlliedDifficulty = draft.AlliedDifficulty, EnemyDifficulty = draft.EnemyDifficulty, TacticalMode = TacticalMode.Sandbox,
                    AttackMethod = draft.Attack ?? AttackMethod.Standard, Ammunition = draft.Ammo ?? true, PilotAbilities = draft.Pilots ?? true,
                    BattlefieldSupport = draft.Support ?? true, Environment = draft.Environment ?? true, Fire = draft.Fire ?? true,
                    Rules = draft.Options ?? OptionalBattleRules.All
                };
                if (draft.VictoryPoints.Count > 0)
                    scenario.Objectives = SelectedMission().Objectives.Select(ScenarioObjectiveFile.From).ToList();
                var size = ArmyBattleSetup.ResolveSize(drafts[0], drafts.Max(force => force.Slots.Count));
                var board = playtestMap == null && useProcedural ?
                    BattlefieldView.GenerateScenarioBoard(scenario, catalog, size, generation) : null;
                var document = playtestMap ?? (board != null ? MapDocument.Capture(board.Create(null, null, out _), board.RoadPorts) :
                    MapDocument.Capture(MissionBoard.Create(size, SelectedMission(), null, out _)));
                scenario.SetMap(document, playtestMap != null ? "Custom" : board != null ? "Generated" : "Existing");
                SaveTacticalDraft();
                ClosePopup();
                SetNoFocus();
                root.gameObject.SetActive(false);
                EditCustomScenario(scenario, board);
            }
            catch (Exception issue) when (ArmyLibrary.FileError(issue)) { Notify(issue.Message); }
        }

        private TacticalDraftFile CaptureTacticalDraft()
        {
            var rules = CaptureRules?.Invoke() ?? default;
            return new TacticalDraftFile
            {
                Mode = battleMode, Year = battle.Year, Budget = battle.Budget, Historical = battle.Historical, Scale = scale,
                Capacity = customCapacity, Size = mapOverride, Faction = sandboxRestrictions.Faction, Pv = sandboxRestrictions.Pv,
                CapacityEnforced = sandboxRestrictions.Capacity, Mission = selectedMission ?? MissionKind.MeetingEngagement,
                Attacker = missionAttacker, Turns = missionTurnLimit, LayoutSeed = missionSeed,
                VictoryPoints = new Dictionary<string, int>(missionVp), Procedural = useProcedural, MapRecipe = TacticalDraftFile.Recipe.Capture(generation),
                AlliedAi = automation.AlliedAi, EnemyAi = automation.EnemyAi, Playback = automation.Mode,
                AlliedDifficulty = automation.Allied, EnemyDifficulty = automation.Enemy, BattleSeed = automation.BattleSeed,
                BatchCount = automation.BatchCount, Forces = drafts.Select((draft, i) =>
                    draft.ToFile(libraryEntries[i]?.Id ?? draftIds[i], armyNames[i])).ToArray(),
                Map = playtestMap == null ? null : JObject.Parse(JsonUtility.ToJson(playtestMap)),
                Attack = rules.Attack, Ammo = rules.Ammo, Pilots = rules.Pilots, Support = rules.Support,
                Environment = rules.Environment, Fire = rules.Fire, Options = rules.Options
            };
        }

        private void TryRestoreTacticalDraft()
        {
            if (draftPath == null) return;
            if (loadedDraft)
            {
                if (storedTacticalRules is { } state) RestoreRules?.Invoke(state);
                return;
            }
            loadedDraft = true;
            if (!File.Exists(draftPath)) return;
            try
            {
                var file = TacticalDraftFile.Read(draftPath, battleMode, battleMaps);
                (battle.Year, battle.Budget, battle.Historical) = (file.Year, file.Budget, battleMode == TacticalMode.Skirmish || file.Historical);
                (scale, mapOverride, customCapacity) = (file.Scale, file.Size, file.Capacity);
                if (battleMode == TacticalMode.Sandbox) sandboxRestrictions = (file.Faction, file.Pv, file.CapacityEnforced);
                (selectedMission, missionAttacker, missionTurnLimit, missionSeed) = (file.Mission, file.Attacker, file.Turns, file.LayoutSeed);
                foreach (var pair in file.VictoryPoints ?? new Dictionary<string, int>()) missionVp[pair.Key] = pair.Value;
                useProcedural = file.Procedural;
                generation = file.MapRecipe.Create();
                UsePlaytestMap(file.GetMap());
                var playback = file.AlliedAi && file.EnemyAi ?
                    (file.Playback == ArmyPlayback.Manual ? ArmyPlayback.Visual : file.Playback) : ArmyPlayback.Manual;
                automation = new ArmyAutomation(playback, file.AlliedDifficulty, file.EnemyDifficulty, file.BattleSeed,
                    file.BatchCount, file.AlliedAi, file.EnemyAi);
                for (int i = 0; i < drafts.Length; i++)
                {
                    drafts[i] = ArmyDraft.FromFile(catalog, file.Forces[i]);
                    armyNames[i] = file.Forces[i].Name;
                    draftIds[i] = file.Forces[i].ArmyId;
                }
                year.SetTextWithoutNotify(battle.Year.ToString(CultureInfo.InvariantCulture));
                storedTacticalRules = new RuleState(file.Attack, file.Ammo, file.Pilots, file.Support, file.Environment, file.Fire, file.Options);
                RestoreRules?.Invoke(storedTacticalRules.Value);
            }
            catch (Exception issue) when (ArmyLibrary.FileError(issue))
            {
                draftUnreadable = true;
                Notify($"Saved setup was preserved. {issue.Message}");
            }
        }

        private void SaveTacticalDraft()
        {
            if (draftPath == null) return;
            storedTacticalRules = CaptureRules?.Invoke();
            if (draftUnreadable || invalidYear || invalidBudget || invalidCapacity) return;
            try { CaptureTacticalDraft().Write(draftPath); }
            catch (Exception issue) when (ArmyLibrary.FileError(issue)) { Debug.LogWarning($"Could not save {battleMode} setup: {issue.Message}"); }
        }
    }

    internal sealed partial class ArmyDraft
    {
        internal ArmyDraft NewQuickDraft() => new(catalog)
        {
            Year = Year, FactionId = FactionId, Historical = Historical, Scale = Scale,
            CustomBudget = CustomBudget, CustomCapacity = CustomCapacity, ScaleSupportEnabled = ScaleSupportEnabled
        };
    }
}
