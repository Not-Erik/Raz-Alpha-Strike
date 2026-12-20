using System;
using System.Collections.Generic;
using System.Globalization;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        private Action<ScenarioFile> finishScenarioForces;
        private ScenarioFile scenarioSource;

        internal void EditScenarioForces(ScenarioFile source, Action<ScenarioFile> finish)
        {
            scenarioSource = source;
            finishScenarioForces = finish;
            var shared = source.Forces[0]?.Restrictions ?? source.Forces[1]?.Restrictions;
            if (source.TacticalMode == TacticalMode.Sandbox)
                sandboxRestrictions = (shared?.FactionRestriction ?? source.Historical, shared?.PvRestriction ?? true,
                    shared?.CapacityRestriction ?? false);
            battle = (source.Year, shared?.CustomPvBudget ?? shared?.PvBudget ?? 200, source.Historical, shared?.AllowSandboxPvOverage ?? false);
            scale = source.Scale;
            customCapacity = IsSandboxSetup ? source.SandboxSharedCapacity : shared?.CustomCapacity;
            if (IsSandboxSetup) battle.Budget = source.SandboxSharedPv;
            mapOverride = source.GetMap().Size;
            invalidYear = invalidBudget = invalidCapacity = false;
            year.SetTextWithoutNotify(source.Year.ToString(CultureInfo.InvariantCulture));
            budget.SetTextWithoutNotify(battle.Budget?.ToString(CultureInfo.InvariantCulture) ?? "");
            capacity.SetTextWithoutNotify(customCapacity.HasValue ? ForceScaleDefinition.DisplayCapacity(customCapacity.Value) : "");
            for (int side = 0; side < drafts.Length; side++)
            {
                var force = source.Forces[side];
                SetDraft((Team)side, force == null ? NewForce() : ArmyDraft.FromFile(catalog, force),
                    force?.Name ?? SideName((Team)side), null);
            }
            missionButton.interactable = missionSideButton.interactable = automationButton.interactable = false;
            UsePlaytestMap(source.GetMap());
            Caption(missionButton, MissionTemplates.Title(source.Template));
            Caption(missionSideButton, $"{source.Attacker} attacks");
            Caption(launch, "Apply forces");
            armyHistory.Reset(CaptureArmy());
        }

        private void SaveScenarioForces()
        {
            if (invalidBudget || invalidYear || invalidCapacity) { Notify("Correct the shared force settings first."); return; }
            var draft = scenarioSource.Copy();
            draft.Year = battle.Year;
            draft.Scale = scale;
            draft.Historical = battle.Historical;
            if (IsSandboxSetup)
            {
                draft.SandboxSharedPv = battle.Budget;
                draft.SandboxSharedCapacity = customCapacity;
            }
            for (int side = 0; side < drafts.Length; side++)
                draft.Forces[side] = drafts[side].ToFile(scenarioSource.Forces[side]?.ArmyId ?? Guid.NewGuid(), armyNames[side]);
            var ids = new HashSet<Guid>();
            foreach (var force in draft.Forces)
            foreach (var unit in force.Units)
                if (!ids.Add(unit.Id))
                {
                    unit.Id = Guid.NewGuid();
                    unit.Pilot.Id = Guid.NewGuid();
                    ids.Add(unit.Id);
                }
            ClosePopup();
            SetNoFocus();
            root.gameObject.SetActive(false);
            finishScenarioForces(draft);
        }
    }
}
