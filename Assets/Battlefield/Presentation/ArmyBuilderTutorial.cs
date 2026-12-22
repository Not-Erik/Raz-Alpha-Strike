using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class ArmyBuilderView
    {
        internal void PrepareTutorial(bool pilot)
        {
            title.text = "Training Army Builder";
            battle.Historical = false;
            if (!pilot) return;
            string blocked = drafts[0].TryAdd("practice-mech", out var slot);
            if (blocked != null) throw new InvalidDataException(blocked);
            slot.Pilot = new BattlePilot(slot.Pilot.Id, "Training Pilot", "", slot.Pilot.Skill);
        }

        internal bool TutorialCompleted(TutorialGoal goal) => goal switch
        {
            TutorialGoal.ArmyScale => scale == ForceScale.Scale1,
            TutorialGoal.ArmyAdd => drafts[0].Slots.Count > 0,
            TutorialGoal.ArmyPilot => drafts[0].Slots.FirstOrDefault()?.Pilot.Name is { } name && name != "Training Pilot",
            _ => false
        };
    }

    internal sealed partial class PrototypeHud
    {
        private ArmyBuilderView tutorialArmy, priorTutorialArmy;

        private bool OpenTutorialArmy(bool pilot)
        {
            try
            {
                string directory = tutorialStore.PracticeDirectory;
                string catalogPath = Path.Combine(directory, "catalog.json");
                var catalogSource = Resources.Load<TextAsset>("TutorialPracticeCatalog") ??
                    throw new InvalidDataException("The practice catalog is unavailable.");
                Directory.CreateDirectory(directory);
                if (!File.Exists(catalogPath) || File.ReadAllText(catalogPath) != catalogSource.text)
                    ArmyLibrary.WriteAtomic(catalogPath, Encoding.UTF8.GetBytes(catalogSource.text), File.Exists(catalogPath));
                priorTutorialArmy = armyBuilder;
                var catalog = LocalUnitDatabase.Load(catalogPath);
                tutorialArmy = new ArmyBuilderView(canvasRect, catalog, () => new ArmySetupRules(true, true, true, true, true),
                    _ => { ShowHint("This practice roster does not deploy. Use Next or Exit to return to the tutorial library."); return false; },
                    ExitTutorial, new ArmyLibrary(Path.Combine(directory, "Armies")));
                tutorialArmy.PrepareTutorial(pilot);
                armyBuilder = tutorialArmy;
                tutorialArmy.Open(width, height, touch);
                return true;
            }
            catch (Exception error) when (ArmyLibrary.FileError(error))
            {
                CloseTutorialArmy();
                tutorialMessage = error.Message;
                return false;
            }
        }

        private void CloseTutorialArmy()
        {
            if (tutorialArmy == null) return;
            tutorialArmy.DisposeCampaignRoster();
            armyBuilder = priorTutorialArmy;
            tutorialArmy = priorTutorialArmy = null;
        }
    }
}
