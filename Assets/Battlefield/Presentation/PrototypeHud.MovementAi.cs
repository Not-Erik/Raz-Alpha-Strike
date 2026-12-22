using System;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action aiOpen, aiUrban, aiMixed, aiBridges;
        private Action mechShowcase, mechScaleShowcase;
        private Action vehicleShowcase;

        internal void ConfigureMechShowcase(Action show) => mechShowcase = show;
        internal void ConfigureMechScaleShowcase(Action show) => mechScaleShowcase = show;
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

        private void RegisterAiScenarios()
        {
            RegisterScenario("BattleMech scale showcase", mechScaleShowcase, ScenarioCategory.Miniatures);
            RegisterScenario("BattleMech model showcase", mechShowcase, ScenarioCategory.Miniatures);
            RegisterScenario("Vehicle and infantry model showcase", vehicleShowcase, ScenarioCategory.Miniatures);
            Ai("AI movement · Open", aiOpen, AiScenarioKind.Movement);
            Ai("AI movement · Urban", aiUrban, AiScenarioKind.Movement);
            Ai("AI movement · Mixed units", aiMixed, AiScenarioKind.Movement);
            Ai("AI movement · Bridges", aiBridges, AiScenarioKind.Movement);
            Ai("AI combat · Target priority", aiCombatPriority, AiScenarioKind.Combat);
            Ai("AI combat · Mixed and melee", aiCombatMixed, AiScenarioKind.Combat);
            Ai("AI heat · Cooling and withdrawal", aiHeatCooling, AiScenarioKind.Heat);
            Ai("AI heat · Finishing and risk", aiHeatFinishing, AiScenarioKind.Heat);
            Ai("AI combat · Combined arms", aiCombinedArms, AiScenarioKind.Support);
            Ai("AI movement · Airlift and bridges", aiAirlift, AiScenarioKind.Support);

            void Ai(string name, Action launch, AiScenarioKind kind) => RegisterScenario(name, launch, ScenarioCategory.Ai, kind);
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
                drawerCursor += DrawerButtonHeight + 4;
            }
        }
    }
}
