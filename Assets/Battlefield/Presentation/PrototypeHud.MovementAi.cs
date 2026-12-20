using System;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action aiOpen, aiUrban, aiMixed, aiBridges;
        private Action mechShowcase;
        private Action vehicleShowcase;

        internal void ConfigureMechShowcase(Action show) => mechShowcase = show;
        internal void ConfigureVehicleShowcase(Action show) => vehicleShowcase = show;
        private (Func<string> Label, Action Change) aiControl, aiPersonality, aiLog;
        private (Func<string> Label, Action Change) aiCombatControl;
        private Action aiCombatPriority, aiCombatMixed, aiHeatCooling, aiHeatFinishing, aiCombinedArms, aiAirlift;

        internal void ConfigureAiCombat(Action priority, Action mixed, Action cooling, Action finishing, Action combined,
            Action airlift, Func<string> label, Action change)
        {
            (aiCombatPriority, aiCombatMixed) = (priority, mixed);
            (aiHeatCooling, aiHeatFinishing) = (cooling, finishing);
            aiCombinedArms = combined;
            aiAirlift = airlift;
            aiCombatControl = (label, change);
        }

        internal void ConfigureAiMovement(Action open, Action urban, Action mixed, Action bridges,
            Func<string> control, Action changeControl, Func<string> personality, Action changePersonality,
            Func<string> log, Action changeLog)
        {
            (aiOpen, aiUrban, aiMixed, aiBridges) = (open, urban, mixed, bridges);
            aiControl = (control, changeControl);
            aiPersonality = (personality, changePersonality);
            aiLog = (log, changeLog);
        }

        private void AddMovementAiScenarios()
        {
            if (mechShowcase != null) AddScenario("BattleMech model showcase", mechShowcase);
            if (vehicleShowcase != null) AddScenario("Vehicle and infantry model showcase", vehicleShowcase);
            if (aiOpen == null) return;
            AddScenario("AI movement · Open", aiOpen);
            AddScenario("AI movement · Urban", aiUrban);
            AddScenario("AI movement · Mixed units", aiMixed);
            AddScenario("AI movement · Bridges", aiBridges);
            if (aiCombatPriority != null)
            {
                AddScenario("AI combat · Target priority", aiCombatPriority);
                AddScenario("AI combat · Mixed and melee", aiCombatMixed);
                AddScenario("AI heat · Cooling and withdrawal", aiHeatCooling);
                AddScenario("AI heat · Finishing and risk", aiHeatFinishing);
                AddScenario("AI combat · Combined arms", aiCombinedArms);
                AddScenario("AI movement · Airlift and bridges", aiAirlift);
            }
        }

        private void AddMovementAiSettings()
        {
            if (aiControl.Label == null) return;
            AddSetting(aiControl);
            if (aiCombatControl.Label != null) AddSetting(aiCombatControl);
            if (showMissionAi?.Invoke() == true) AddSetting(missionAiSetting);
            AddSetting(aiPersonality);
            AddSetting(aiLog);

            void AddSetting((Func<string> Label, Action Change) setting)
            {
                AddButton(setting.Label(), setting.Label(), () => { setting.Change(); DrawDrawer(); });
                drawerCursor += touch + 4;
            }
        }
    }
}
