using System;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class AutomatedBattleCommandLine
    {
        public const int SuiteCount = 288;
        public const int BenchmarkCount = 9;
        internal static bool Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RunFromPlayer()
        {
            if (Application.isEditor) return;
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-alphastrike-mission-balance");
            bool balance = index >= 0;
            if (!balance) index = Array.IndexOf(args, "-alphastrike-batch");
            bool benchmark = !balance && index < 0;
            if (benchmark) index = Array.IndexOf(args, "-alphastrike-benchmark");
            if (index < 0) return;
            Active = true;
            if (index + 1 >= args.Length)
            {
                Debug.LogError("An output CSV path is required.");
                Application.Quit(2);
                return;
            }
            int seedIndex = Array.IndexOf(args, "-alphastrike-seed");
            uint seed = 6000;
            if (seedIndex >= 0 && (seedIndex + 1 >= args.Length || !uint.TryParse(args[seedIndex + 1], out seed)))
            {
                Debug.LogError("The batch seed must be an unsigned integer.");
                Application.Quit(2);
                return;
            }
            try
            {
                int faults = balance ? MissionBalanceBatch.Run(args[index + 1], seed) : Run(args[index + 1], seed, benchmark);
                Application.Quit(faults > 0 ? 1 : 0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(2);
            }
        }

        public static int Run(string path, uint seed, bool benchmark)
        {
            int faults = 0;
            var jobs = new AutomatedBatch(benchmark ? BenchmarkCount : SuiteCount, index => Create(index, seed, benchmark));
            jobs.Run(path, (index, result) =>
            {
                if (result.Status != AutomatedBattleStatus.Completed || result.RejectedCommands > 0) faults++;
                if (result.Status != AutomatedBattleStatus.Completed || result.RejectedCommands > 0)
                    Debug.LogWarning($"Batch case {index}: {result.Mission} · {result.Status}, rejected {result.RejectedCommands}. {result.Detail}");
            });
            return faults;
        }

        private static AutomatedBattle Create(int index, uint seed, bool benchmark)
        {
            if (benchmark)
            {
                int units = (index / 3) switch { 0 => 24, 1 => 48, _ => 80 };
                var terrain = (AiTerrain)(index % 3);
                var mission = terrain switch
                {
                    AiTerrain.Open => MissionKind.Breakthrough,
                    AiTerrain.Urban => MissionKind.Strike,
                    _ => MissionKind.Flank
                };
                return AutomatedBattleFactory.Fixture(mission, Team.Allied, unchecked(seed + (uint)index),
                    AiDifficulty.Hard, AiDifficulty.Hard, units, terrain, (AttackMethod)(index % 3), turnLimit: 3);
            }
            int missionIndex = index / 16;
            int a = index % 16 / 4, b = index % 4;
            int pair = Math.Min(a, b) * 4 + Math.Max(a, b);
            int balanced = missionIndex + pair;
            var attacker = ((missionIndex + a + b) & 1) == 0 ? Team.Allied : Team.Enemy;
            return AutomatedBattleFactory.Fixture(MissionTemplates.All[missionIndex], attacker,
                unchecked(seed + (uint)(missionIndex * 16 + pair)), (AiDifficulty)a, (AiDifficulty)b, 8,
                (AiTerrain)(balanced % 3), (AttackMethod)(balanced % 3));
        }
    }
}
