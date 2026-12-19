using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AlphaStrike.Battlefield
{
    public enum AiOperation { Step, Movement, Combat, Objective, LineOfSight, Support }

    public sealed class AiPerformance
    {
        private const int SampleLimit = 8192;
        private readonly List<double>[] times = new List<double>[6];
        private readonly long[] allocated = new long[6], calls = new long[6];

        public long PeakManagedBytes { get; private set; }
        public long LosCacheHits { get; internal set; }
        public bool AllocationsMeasured { get; }

        public AiPerformance()
        {
            for (int i = 0; i < times.Length; i++) times[i] = new List<double>();
            AllocationsMeasured = GC.GetAllocatedBytesForCurrentThread() > 0;
        }

        internal void Record(AiOperation operation, long start, long bytes)
        {
            int index = (int)operation;
            double elapsed = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            if (AllocationsMeasured) allocated[index] += GC.GetAllocatedBytesForCurrentThread() - bytes;
            long sample = calls[index]++;
            var list = times[index];
            if (list.Count < SampleLimit) list.Add(elapsed);
            else
            {
                // A fixed reservoir samples long battles without retaining all diagnostic data.
                ulong key = unchecked((ulong)(sample + 1) * 11400714819323198485ul);
                long slot = (long)((key ^ (key >> 32)) % (ulong)(sample + 1));
                if (slot < SampleLimit) list[(int)slot] = elapsed;
            }
        }

        internal void SampleHeap() => PeakManagedBytes = Math.Max(PeakManagedBytes, GC.GetTotalMemory(false));
        public IReadOnlyList<double> Samples(AiOperation operation) => times[(int)operation];
        public long Calls(AiOperation operation) => calls[(int)operation];
        public long AllocatedBytes(AiOperation operation) => allocated[(int)operation];
    }

    internal static class AiProfile
    {
        [ThreadStatic] private static AiPerformance active;
        internal static Context Use(AiPerformance profile) => new(profile);
        internal static Measurement Measure(AiOperation operation) => active == null ? default : new Measurement(active, operation);
        internal static void LosHit() { if (active != null) active.LosCacheHits++; }

        internal readonly struct Context : IDisposable
        {
            private readonly AiPerformance previous;
            internal Context(AiPerformance profile) { previous = active; active = profile; }
            public void Dispose() => active = previous;
        }

        internal readonly struct Measurement : IDisposable
        {
            private readonly AiPerformance profile;
            private readonly AiOperation operation;
            private readonly long start, bytes;
            internal Measurement(AiPerformance profile, AiOperation operation)
            {
                this.profile = profile; this.operation = operation;
                start = Stopwatch.GetTimestamp();
                bytes = profile.AllocationsMeasured ? GC.GetAllocatedBytesForCurrentThread() : 0;
            }
            public void Dispose() => profile?.Record(operation, start, bytes);
        }
    }
}
