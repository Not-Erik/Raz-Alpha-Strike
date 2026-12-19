using System;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action aiOpen, aiUrban, aiMixed, aiBridges;
        private (Func<string> Label, Action Change) aiControl, aiPersonality, aiLog;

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
            if (aiOpen == null) return;
            AddScenario("AI movement · Open", aiOpen);
            AddScenario("AI movement · Urban", aiUrban);
            AddScenario("AI movement · Mixed units", aiMixed);
            AddScenario("AI movement · Bridges", aiBridges);
        }

        private void AddMovementAiSettings()
        {
            if (aiControl.Label == null) return;
            AddSetting(aiControl);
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
