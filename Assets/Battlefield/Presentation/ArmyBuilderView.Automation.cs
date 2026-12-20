using System;
using System.Linq;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal enum ArmyPlayback { Manual, Visual, Accelerated, Headless }

    internal readonly struct ArmyAutomation
    {
        internal readonly ArmyPlayback Mode;
        internal readonly AiDifficulty Allied, Enemy;
        private readonly uint seed;
        private readonly int count;
        internal uint BattleSeed => count == 0 ? 1u : seed;
        internal int BatchCount => count == 0 ? 10 : count;

        internal ArmyAutomation(ArmyPlayback mode, AiDifficulty allied, AiDifficulty enemy, uint seed, int count)
        {
            Mode = mode; Allied = allied; Enemy = enemy; this.seed = seed; this.count = Math.Clamp(count, 1, 2000);
        }
    }

    internal sealed partial class ArmyBuilderView
    {
        private readonly Button automationButton;
        private ArmyAutomation automation;

        private void PickAutomation()
        {
            Pick("Battle control", new[]
            {
                ("mode", $"Playback · {automation.Mode}"),
                ("allied", $"BLUFOR · {automation.Allied}"),
                ("enemy", $"REDFOR · {automation.Enemy}"),
                ("seed", $"Starting seed · {automation.BattleSeed}"),
                ("count", $"Headless battles · {automation.BatchCount}")
            }, null, selection =>
            {
                switch (selection)
                {
                    case "mode":
                        Pick("Playback", Enum.GetNames(typeof(ArmyPlayback)).Select(name => (name, name)),
                            automation.Mode.ToString(), mode => Apply(mode: Enum.Parse<ArmyPlayback>(mode)));
                        break;
                    case "allied":
                    case "enemy":
                        Pick(selection == "allied" ? "BLUFOR difficulty" : "REDFOR difficulty",
                            new[] { AiDifficulty.Easy, AiDifficulty.Normal, AiDifficulty.Hard, AiDifficulty.Expert }
                                .Select(value => (value.ToString(), value.ToString())),
                            (selection == "allied" ? automation.Allied : automation.Enemy).ToString(), difficulty =>
                            {
                                var preset = Enum.Parse<AiDifficulty>(difficulty);
                                if (selection == "allied") Apply(allied: preset);
                                else Apply(enemy: preset);
                            });
                        break;
                    case "seed":
                        EditGroupText("Starting seed (0–4294967295)", automation.BattleSeed.ToString(), value =>
                        {
                            if (uint.TryParse(value, out uint result)) Apply(seed: result);
                            else Notify("Use an unsigned whole number for the seed.");
                        });
                        break;
                    case "count":
                        EditGroupText("Headless battle count (1–2000)", automation.BatchCount.ToString(), value =>
                        {
                            if (int.TryParse(value, out int result) && result is >= 1 and <= 2000) Apply(count: result);
                            else Notify("Enter a battle count from 1 through 2000.");
                        });
                        break;
                }
            });

            void Apply(ArmyPlayback? mode = null, AiDifficulty? allied = null, AiDifficulty? enemy = null,
                uint? seed = null, int? count = null)
            {
                automation = new ArmyAutomation(mode ?? automation.Mode, allied ?? automation.Allied,
                    enemy ?? automation.Enemy, seed ?? automation.BattleSeed, count ?? automation.BatchCount);
                Caption(automationButton, $"Battle control · {automation.Mode}");
                RecordArmy();
            }
        }
    }
}
