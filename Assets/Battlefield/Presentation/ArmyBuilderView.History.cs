using System;
using System.Linq;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        internal readonly struct RuleState
        {
            internal readonly AttackMethod? Attack;
            internal readonly bool? Ammo, Pilots, Support, Environment, Fire;
            internal readonly OptionalBattleRules? Options;
            internal RuleState(AttackMethod? attack, bool? ammo, bool? pilots, bool? support, bool? environment,
                bool? fire, OptionalBattleRules? options) =>
                (Attack, Ammo, Pilots, Support, Environment, Fire, Options) =
                    (attack, ammo, pilots, support, environment, fire, options);
        }

        private sealed class ArmyState
        {
            internal ArmyDraft[] Drafts;
            internal ArmyLibrary.Entry?[] Files;
            internal string[] Names;
            internal Guid?[] Selected;
            internal (int Year, int? Budget, bool Historical, bool AllowSandboxPvOverage) Battle;
            internal (bool InvalidYear, bool InvalidBudget, bool InvalidCapacity) Invalid;
            internal (string Year, string Budget, string Capacity) Text;
            internal ForceScale Scale;
            internal MapSize? Map;
            internal int? Capacity;
            internal ArmyAutomation Automation;
            internal MapGenerationSettings Generation;
            internal bool Procedural;
            internal MissionKind? Mission;
            internal Team Attacker;
            internal int? TurnLimit;
            internal int Seed;
            internal KeyValuePair<string, int>[] VictoryPoints;
            internal RuleState Rules;
            internal (bool Faction, bool Pv, bool Capacity) Restrictions;
            internal MapDocument PlaytestMap;

            internal static bool Same(ArmyState a, ArmyState b) => a.Battle == b.Battle && a.Invalid == b.Invalid &&
                a.Text == b.Text && a.Scale == b.Scale && a.Map == b.Map && a.Capacity == b.Capacity &&
                a.Mission == b.Mission && a.Attacker == b.Attacker && a.TurnLimit == b.TurnLimit && a.Seed == b.Seed &&
                a.VictoryPoints.SequenceEqual(b.VictoryPoints) && a.Automation.Equals(b.Automation) &&
                a.Generation.Equals(b.Generation) && a.Procedural == b.Procedural && a.Rules.Equals(b.Rules) &&
                a.Restrictions == b.Restrictions && ReferenceEquals(a.PlaytestMap, b.PlaytestMap) &&
                a.Names.SequenceEqual(b.Names) && a.Files.SequenceEqual(b.Files) &&
                a.Drafts.Zip(b.Drafts, (left, right) => left.SameContents(right)).All(same => same);
        }

        private readonly EditorHistory<ArmyState> armyHistory = new(ArmyState.Same);
        private bool replayingArmy;
        internal Func<RuleState> CaptureRules { get; set; }
        internal Action<RuleState> RestoreRules { get; set; }

        private ArmyState CaptureArmy() => new()
        {
            Drafts = drafts.Select(draft => draft.ForHistory()).ToArray(),
            Files = (ArmyLibrary.Entry?[])libraryEntries.Clone(),
            Names = (string[])armyNames.Clone(),
            Selected = selection.Select(slot => slot?.Id).ToArray(),
            Battle = battle,
            Invalid = (invalidYear, invalidBudget, invalidCapacity),
            Text = (year.text, budget.text, capacity.text),
            Scale = scale,
            Map = mapOverride,
            Capacity = customCapacity,
            Automation = automation,
            Generation = generation,
            Procedural = useProcedural,
            Mission = selectedMission,
            TurnLimit = missionTurnLimit,
            Seed = missionSeed,
            VictoryPoints = missionVp.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray(),
            Attacker = missionAttacker,
            Rules = CaptureRules?.Invoke() ?? default,
            Restrictions = sandboxRestrictions,
            PlaytestMap = playtestMap
        };

        private void RecordArmy(bool finishedText = false)
        {
            if (replayingArmy || !IsOpen || EditorHistoryInput.Typing && !finishedText) return;
            armyHistory.Record(CaptureArmy());
        }

        private void StepArmy(bool forward)
        {
            if (pilotEditor.IsOpen)
            {
                pilotEditor.StepHistory(forward);
                return;
            }
            if (libraryView.IsOpen || randomForce.IsOpen || rosterModelPicker?.IsOpen == true) return;
            armyHistory.Step(forward, state =>
            {
                replayingArmy = true;
                try
                {
                    ClosePopup();
                    browser.DismissPopup();
                    rosterUndo = null;
                    (battle, scale, mapOverride, customCapacity) = (state.Battle, state.Scale, state.Map, state.Capacity);
                    (invalidYear, invalidBudget, invalidCapacity) = state.Invalid;
                    (automation, generation, useProcedural, selectedMission, missionAttacker) =
                        (state.Automation, state.Generation, state.Procedural, state.Mission, state.Attacker);
                    (missionTurnLimit, missionSeed) = (state.TurnLimit, state.Seed);
                    missionVp.Clear();
                    foreach (var pair in state.VictoryPoints) missionVp.Add(pair.Key, pair.Value);
                    sandboxRestrictions = state.Restrictions;
                    UsePlaytestMap(state.PlaytestMap);
                    RestoreRules?.Invoke(state.Rules);
                    year.SetTextWithoutNotify(state.Text.Year);
                    budget.SetTextWithoutNotify(state.Text.Budget);
                    capacity.SetTextWithoutNotify(state.Text.Capacity);
                    for (int side = 0; side < drafts.Length; side++)
                    {
                        drafts[side] = state.Drafts[side].ForHistory();
                        drafts[side].ReprojectCatalog();
                        libraryEntries[side] = state.Files[side];
                        armyNames[side] = state.Names[side];
                        selection[side] = drafts[side].Slots.FirstOrDefault(slot => slot.Id == state.Selected[side]);
                    }
                    if (IsCampaignRoster) ConfigureCampaign(campaignStart);
                    Caption(automationButton, $"Battle control · {automation.Mode}");
                    RefreshMapCaption();
                    if (finishScenarioForces == null)
                    {
                        Caption(missionButton, selectedMission.HasValue ? MissionTemplates.Title(selectedMission.Value) : "Skirmish");
                        Caption(missionSideButton, missionAttacker + " attacks");
                    }
                    Refresh();
                    Notify(forward ? "Redone." : "Undone.");
                    return true;
                }
                finally { replayingArmy = false; }
            });
        }
    }

    internal sealed partial class ArmyDraft
    {
        internal ArmyDraft ForHistory()
        {
            var copy = new ArmyDraft(catalog)
            {
                FactionId = FactionId, CampaignAllegiance = CampaignAllegiance, Year = Year, Historical = Historical, CustomBudget = CustomBudget, Scale = Scale,
                CustomCapacity = CustomCapacity, MapOverride = MapOverride, CustomSupportBudget = CustomSupportBudget,
                AllowSandboxPvOverage = AllowSandboxPvOverage, Organization = Organization, ScaleSupportEnabled = ScaleSupportEnabled,
                FactionRestriction = FactionRestriction, PvRestriction = PvRestriction, CapacityRestriction = CapacityRestriction,
                SandboxPvOverride = SandboxPvOverride, SandboxCapacityOverride = SandboxCapacityOverride
            };
            foreach (var slot in slots) copy.slots.Add(slot.ForHistory());
            foreach (var group in groups)
                copy.groups.Add(new ForceGroup(group.Id, group.Label, group.Kind, group.Size, group.Role, group.Collapsed));
            Array.Copy(support, copy.support, support.Length);
            copy.commands.UnionWith(commands);
            return copy;
        }

        internal bool SameContents(ArmyDraft other) => FactionId == other.FactionId && Organization == other.Organization &&
            CustomSupportBudget == other.CustomSupportBudget && SandboxPvOverride == other.SandboxPvOverride &&
            SandboxCapacityOverride == other.SandboxCapacityOverride && support.SequenceEqual(other.support) && commands.SetEquals(other.commands) &&
            slots.Select(Identity).SequenceEqual(other.slots.Select(Identity)) &&
            groups.Select(Group).SequenceEqual(other.groups.Select(Group));

        private static (Guid, string, BattlePilot, ArmyOfficer, Guid?, SpecialMunitions, ArtilleryAmmo, string, string, string) Identity(ArmySlot slot) =>
            (slot.Id, slot.VariantId, slot.Pilot, slot.Officer, slot.GroupId, slot.Munitions, slot.Artillery,
                slot.ModelAsset, slot.PaintAsset, slot.PaintScheme);

        private static (Guid, string, ArmyOrganization, int, TacticalRole) Group(ForceGroup group) =>
            (group.Id, group.Label, group.Kind, group.Size, group.Role);
    }
}
