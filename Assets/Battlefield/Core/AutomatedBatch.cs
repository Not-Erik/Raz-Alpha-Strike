using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace AlphaStrike.Battlefield
{
    public sealed class AutomatedBatch
    {
        private const string ResultHeader = "seed,mission,attacker,allied_difficulty,enemy_difficulty,status,result,turns,allied_vp,enemy_vp,allied_casualties,enemy_casualties,allied_extracted,enemy_extracted,allied_surviving_pv,enemy_surviving_pv,allied_objectives,enemy_objectives,steps,rejected,ineffective_rounds,reversals,fingerprint,peak_managed_bytes,los_cache_hits,detail";
        private const string PerformanceHeader = "seed,mission,allied_difficulty,enemy_difficulty,operation,calls,samples,p50_ms,p90_ms,p95_ms,p99_ms,max_ms,allocated_bytes";
        private readonly Func<int, AutomatedBattle> create;
        private readonly int count;
        private int control, finished;
        private volatile AutomatedBattle current;
        private volatile AutomatedBattleResult latest;

        public int Count => count;
        public int Finished => Volatile.Read(ref finished);
        public AutomatedBattleResult Latest => latest;
        public bool Paused => Volatile.Read(ref control) == 1;
        public bool Terminated => Volatile.Read(ref control) == 2;

        public AutomatedBatch(int count, Func<int, AutomatedBattle> create)
        {
            if (count is < 1 or > 2000) throw new ArgumentOutOfRangeException(nameof(count));
            this.count = count;
            this.create = create ?? throw new ArgumentNullException(nameof(create));
        }

        public void Pause()
        {
            Interlocked.CompareExchange(ref control, 1, 0);
            if (Paused) current?.Pause();
        }

        public void Resume()
        {
            Interlocked.CompareExchange(ref control, 0, 1);
            if (!Terminated) current?.Resume();
        }

        public void Terminate()
        {
            Interlocked.Exchange(ref control, 2);
            current?.Terminate();
        }

        public void Run(string outputPath, Action<int, AutomatedBattleResult> progress = null)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            Directory.CreateDirectory(directory);
            using var writer = new StreamWriter(outputPath, append: false);
            writer.WriteLine(ResultHeader);
            string metricsPath = Path.Combine(directory, Path.GetFileNameWithoutExtension(outputPath) + "_performance.csv");
            using var metrics = new StreamWriter(metricsPath, append: false);
            metrics.WriteLine(PerformanceHeader);
            for (int i = 0; i < count && !Terminated; i++)
            {
                while (Paused) Thread.Sleep(20);
                if (Terminated) break;
                try
                {
                    var battle = create(i);
                    current = battle;
                    while (true)
                    {
                        if (Terminated) battle.Terminate();
                        else if (Paused) { battle.Pause(); Thread.Sleep(20); continue; }
                        else if (battle.Status == AutomatedBattleStatus.Paused) battle.Resume();
                        if (!battle.Step() && battle.Status != AutomatedBattleStatus.Paused) break;
                    }
                    latest = battle.Result();
                    WriteResult(writer, latest, battle.Performance);
                    WritePerformance(metrics, latest, battle.Performance);
                }
                catch (ArgumentException problem)
                {
                    latest = Fault(i, problem.Message);
                    WriteResult(writer, latest, null);
                }
                catch (InvalidOperationException problem)
                {
                    latest = Fault(i, problem.Message);
                    WriteResult(writer, latest, null);
                }
                finally { current = null; }
                Interlocked.Increment(ref finished);
                progress?.Invoke(i, latest);
                writer.Flush();
                metrics.Flush();
            }
        }

        public static void SaveSingle(string outputPath, AutomatedBattle battle)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
            using var rows = new StreamWriter(outputPath);
            using var performance = new StreamWriter(Path.ChangeExtension(outputPath, null) + "_performance.csv");
            rows.WriteLine(ResultHeader);
            performance.WriteLine(PerformanceHeader);
            var result = battle.Result();
            WriteResult(rows, result, battle.Performance);
            WritePerformance(performance, result, battle.Performance);
        }

        public static void WriteResult(TextWriter writer, AutomatedBattleResult r, AiPerformance profile) =>
            writer.WriteLine(FormattableString.Invariant(
                $"{r.Seed},{Quote(r.Mission)},{r.Attacker},{r.AlliedDifficulty},{r.EnemyDifficulty},{r.Status},{r.Conclusion},{r.Turns},{r.AlliedVp},{r.EnemyVp},{r.AlliedLost},{r.EnemyLost},{r.AlliedExtracted},{r.EnemyExtracted},{r.AlliedSurvivingPv},{r.EnemySurvivingPv},{r.AlliedObjectives},{r.EnemyObjectives},{r.Steps},{r.RejectedCommands},{r.IneffectiveRounds},{r.Reversals},{r.StateFingerprint:X16},{profile?.PeakManagedBytes ?? 0},{profile?.LosCacheHits ?? 0},{Quote(r.Detail)}"));

        public static void WritePerformance(TextWriter writer, AutomatedBattleResult result, AiPerformance profile)
        {
            foreach (AiOperation operation in Enum.GetValues(typeof(AiOperation)))
            {
                var samples = profile.Samples(operation).ToArray();
                Array.Sort(samples);
                string bytes = profile.AllocationsMeasured
                    ? profile.AllocatedBytes(operation).ToString(CultureInfo.InvariantCulture) : "";
                writer.WriteLine(FormattableString.Invariant(
                    $"{result.Seed},{Quote(result.Mission)},{result.AlliedDifficulty},{result.EnemyDifficulty},{operation},{profile.Calls(operation)},{samples.Length},{Percentile(samples, 0.50):F4},{Percentile(samples, 0.90):F4},{Percentile(samples, 0.95):F4},{Percentile(samples, 0.99):F4},{samples.LastOrDefault():F4},{bytes}"));
            }
        }

        public static double Percentile(IReadOnlyList<double> sorted, double fraction) =>
            sorted.Count == 0 ? 0 : sorted[Math.Clamp((int)Math.Ceiling(sorted.Count * fraction) - 1, 0, sorted.Count - 1)];

        private static string Quote(string text) => "\"" + (text ?? "").Replace("\"", "\"\"") + "\"";
        private static AutomatedBattleResult Fault(int index, string message) =>
            new() { Seed = (uint)index, Status = AutomatedBattleStatus.Faulted, Detail = message };
    }
}
