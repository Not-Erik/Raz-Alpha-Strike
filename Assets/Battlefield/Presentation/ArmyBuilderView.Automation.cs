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
        internal readonly bool AlliedAi, EnemyAi;
        private readonly uint seed;
        private readonly int count;
        internal uint BattleSeed => count == 0 ? 1u : seed;
        internal int BatchCount => count == 0 ? 10 : count;

        internal ArmyAutomation(ArmyPlayback mode, AiDifficulty allied, AiDifficulty enemy, uint seed, int count,
            bool alliedAi = false, bool enemyAi = true)
        {
            Mode = mode; Allied = allied; Enemy = enemy; this.seed = seed; this.count = Math.Clamp(count, 1, 2000);
            AlliedAi = alliedAi; EnemyAi = enemyAi;
        }
    }

    internal sealed partial class ArmyBuilderView
    {
        private readonly Button automationButton;
        private ArmyAutomation automation;

        private void RefreshControlCaption() => Caption(automationButton, battleMode == TacticalMode.Legacy ? $"Battle control · {automation.Mode}" :
            $"Control · {(automation.AlliedAi ? "AI" : "Player")} / {(automation.EnemyAi ? "AI" : "Player")}");

        private void PickAutomation()
        {
            var options = new[]
            {
                ("mode", $"Playback · {automation.Mode}"),
                ("allied", $"BLUFOR · {automation.Allied}"),
                ("enemy", $"REDFOR · {automation.Enemy}"),
                ("seed", $"Starting seed · {automation.BattleSeed}"),
                ("count", $"Headless battles · {automation.BatchCount}")
            };
            if (battleMode != TacticalMode.Legacy)
                options = new[] { ("blue-control", $"BLUFOR control · {(automation.AlliedAi ? "AI" : "Player")}"),
                    ("red-control", $"REDFOR control · {(automation.EnemyAi ? "AI" : "Player")}") }
                    .Concat(options.Where(item => item.Item1 != "count" && (item.Item1 != "mode" || automation.AlliedAi && automation.EnemyAi))).ToArray();
            Pick("Battle control", options, null, selection =>
            {
                switch (selection)
                {
                    case "blue-control": Apply(alliedAi: !automation.AlliedAi); break;
                    case "red-control": Apply(enemyAi: !automation.EnemyAi); break;
                    case "mode":
                        Pick("Playback", Enum.GetNames(typeof(ArmyPlayback)).Where(name => battleMode == TacticalMode.Legacy || name is "Visual" or "Accelerated").Select(name => (name, name)),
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
                uint? seed = null, int? count = null, bool? alliedAi = null, bool? enemyAi = null)
            {
                bool blue = alliedAi ?? automation.AlliedAi, red = enemyAi ?? automation.EnemyAi;
                if (battleMode == TacticalMode.Skirmish && !blue && !red)
                {
                    if (alliedAi.HasValue) red = true;
                    else blue = true;
                }
                var playback = mode ?? automation.Mode;
                if (battleMode != TacticalMode.Legacy)
                    playback = blue && red ? (playback == ArmyPlayback.Manual ? ArmyPlayback.Visual : playback) : ArmyPlayback.Manual;
                automation = new ArmyAutomation(playback, allied ?? automation.Allied,
                    enemy ?? automation.Enemy, seed ?? automation.BattleSeed, count ?? automation.BatchCount, blue, red);
                RefreshControlCaption();
                RecordArmy();
            }
        }
    }
}
