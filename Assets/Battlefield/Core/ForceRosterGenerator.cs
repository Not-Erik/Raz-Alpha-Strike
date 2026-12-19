using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public static class ForceRosterGenerator
    {
        public sealed class Entry
        {
            public UnitDefinition Definition { get; }
            public ForceUnitTraits Traits { get; }
            public int Weight { get; }
            public Entry(UnitDefinition definition, int weight) =>
                (Definition, Traits, Weight) = (definition, new ForceUnitTraits(definition), Math.Clamp(weight, 0, 100));
            internal int Category => Traits.BattleMech ? 0 : Traits.Capacity == 1 ? 2 : 1;
        }

        public sealed class Result
        {
            public IReadOnlyList<Entry> Units { get; }
            public int Skill { get; }
            public long Pv { get; }
            public int Capacity { get; }
            public double Cohesion { get; }
            public ForcePurpose Purpose { get; }
            public ForceExperience Experience { get; }
            public ForceComposition Composition { get; }
            public int Candidates { get; }
            internal Result(Entry[] units, long pv, int capacity, double cohesion, int skill, ForcePurpose purpose,
                ForceExperience experience, ForceComposition composition, int candidates) =>
                (Units, Pv, Capacity, Cohesion, Skill, Purpose, Experience, Composition, Candidates) =
                    (Array.AsReadOnly(units), pv, capacity, cohesion, skill, purpose, experience, composition, candidates);
        }

        private const long Impossible = long.MaxValue / 512;
        private sealed class Bucket
        {
            internal readonly (Entry Entry, long Price)[] Choices;
            internal readonly int Weight, Category, SizeBand;
            internal Bucket(IEnumerable<Entry> entries, int skill)
            {
                Choices = entries.Select(entry => (Entry: entry, Price: CombatPointValue.Adjust(entry.Definition.Profile.Pv, skill)))
                    .OrderBy(entry => entry.Price).ThenBy(entry => entry.Entry.Definition.Id, StringComparer.Ordinal).ToArray();
                Weight = Choices[0].Entry.Weight;
                Category = Choices[0].Entry.Category;
                SizeBand = Math.Min(5, Choices[0].Entry.Definition.Profile.Size) - 1;
            }

            internal int Affordable(long ceiling)
            {
                int low = 0, high = Choices.Length;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (Choices[middle].Price <= ceiling) low = middle + 1;
                    else high = middle;
                }
                return low;
            }
        }

        public static Result Generate(IReadOnlyList<Entry> eligible, int count, int capacity, int pvLimit, int? fixedSkill,
            ForcePurpose purpose, ForceExperience experience, ForceComposition composition, ForceDoctrine doctrine, Random random,
            ForceCohesionWeights weights = null, Func<int, bool> skillAllowed = null)
        {
            if (count is < 1 or > 192 || capacity < count || pvLimit <= 0 || fixedSkill is < 0 or > 7) return null;
            var options = new List<(ForceExperience Experience, ForceComposition Composition)>();
            IEnumerable<ForceExperience> experienceOptions = experience == ForceExperience.Random
                ? new[] { ForceExperience.Militia, ForceExperience.Regular, ForceExperience.Veteran } : new[] { experience };
            IEnumerable<ForceComposition> compositionOptions = composition == ForceComposition.Random
                ? new[] { ForceComposition.BattleMechOnly, ForceComposition.CombinedArms, ForceComposition.Conventional, ForceComposition.Random }
                : new[] { composition };
            foreach (var e in experienceOptions)
            foreach (var c in compositionOptions) options.Add((e, c));

            Bucket[] buckets = null;
            var minimum = new long[3];
            int skill = 0;
            var viable = eligible.Where(entry => entry.Weight > 0 && entry.Definition.Profile.Pv > 0 &&
                entry.Definition.Profile.Size > 0).ToArray();
            while (options.Count > 0)
            {
                int index = random.Next(options.Count);
                (experience, composition) = options[index];
                options.RemoveAt(index);
                skill = fixedSkill ?? (experience == ForceExperience.Militia ? 5 : experience == ForceExperience.Veteran ? 3 : 4);
                if (skillAllowed?.Invoke(skill) == false) continue;
                var candidateBuckets = viable.Where(entry => composition switch
                    {
                        ForceComposition.BattleMechOnly => entry.Traits.BattleMech,
                        ForceComposition.Conventional => entry.Traits.Kind != UnitKind.IndustrialMech && !entry.Traits.BattleMech,
                        ForceComposition.CombinedArms => entry.Traits.Kind != UnitKind.IndustrialMech,
                        _ => true
                    }).GroupBy(entry => (entry.Category, Math.Min(5, entry.Definition.Profile.Size), entry.Weight))
                    .Select(group => new Bucket(group, skill))
                    .OrderBy(bucket => bucket.SizeBand).ThenBy(bucket => bucket.Category).ThenBy(bucket => bucket.Weight).ToArray();
                Array.Fill(minimum, Impossible);
                foreach (var bucket in candidateBuckets)
                    minimum[bucket.Category] = Math.Min(minimum[bucket.Category], bucket.Choices[0].Price);
                bool combined = composition == ForceComposition.CombinedArms;
                if (MinimumPrice(count, capacity, combined, combined, minimum) > pvLimit) continue;
                buckets = candidateBuckets;
                break;
            }
            if (buckets == null) return null;
            if (purpose == ForcePurpose.Random) purpose = (ForcePurpose)random.Next(1, 4);
            weights ??= new ForceCohesionWeights();
            int candidates = count <= 24 ? 36 : 20;
            var finalists = new List<(Entry[] Units, long Pv, int Capacity, double Score)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ceilings = new long[3];
            var available = new int[buckets.Length];
            var bands = new int[5];
            var traits = new ForceUnitTraits[count];
            for (int sample = 0; sample < candidates; sample++)
            {
                var roster = new Entry[count];
                var repeated = new HashSet<string>(StringComparer.Ordinal);
                int free = capacity;
                long pv = pvLimit;
                bool needMech = composition == ForceComposition.CombinedArms, needOther = needMech;
                for (int slot = 0; slot < count; slot++)
                {
                    int remaining = count - slot - 1;
                    for (int c = 0; c < 3; c++)
                        ceilings[c] = pv - MinimumPrice(remaining, free - (c == 2 ? 1 : 2),
                            needMech && c != 0, needOther && c == 0, minimum);
                    Array.Clear(bands, 0, bands.Length);
                    for (int b = 0; b < buckets.Length; b++)
                    {
                        available[b] = buckets[b].Affordable(ceilings[buckets[b].Category]);
                        if (available[b] > 0) bands[buckets[b].SizeBand] =
                            Math.Max(bands[buckets[b].SizeBand], buckets[b].Weight);
                    }
                    int total = bands.Sum();
                    if (total == 0) return null;
                    int roll = random.Next(total), band = 0;
                    while (roll >= bands[band]) roll -= bands[band++];
                    int index = -1, seenBuckets = 0;
                    for (int b = 0; b < buckets.Length; b++)
                    {
                        if (available[b] > 0 && buckets[b].SizeBand == band && random.Next(++seenBuckets) == 0) index = b;
                    }
                    var bucket = buckets[index];
                    var chosen = bucket.Choices[random.Next(available[index])];
                    double target = (double)pv / (remaining + 1);
                    double score = EntryScore(chosen);
                    for (int trial = 0; trial < 3; trial++)
                    {
                        var option = bucket.Choices[random.Next(available[index])];
                        double value = EntryScore(option);
                        if (value > score) (score, chosen) = (value, option);
                    }
                    roster[slot] = chosen.Entry;
                    traits[slot] = chosen.Entry.Traits;
                    repeated.Add(chosen.Entry.Definition.Id);
                    pv -= chosen.Price;
                    free -= chosen.Entry.Traits.Capacity;
                    if (bucket.Category == 0) needMech = false;
                    else needOther = false;

                    double EntryScore((Entry Entry, long Price) entry) =>
                        -Math.Abs(entry.Price - target) / Math.Max(1, target) -
                        (repeated.Contains(entry.Entry.Definition.Id) ? 0.45 : 0) +
                        (purpose == ForcePurpose.Raider ? Math.Min(0.25, entry.Entry.Traits.Speed / 80.0) :
                            purpose == ForcePurpose.Garrison && entry.Entry.Traits.Defense ? 0.22 : 0);
                }
                string signature = string.Join("|", roster.Select(item => item.Definition.Id).OrderBy(id => id, StringComparer.Ordinal));
                if (!seen.Add(signature)) continue;
                var terms = ForceCohesion.Measure(traits, purpose, doctrine, pvLimit - pv, pvLimit);
                finalists.Add((roster, pvLimit - pv, capacity - free, ForceCohesion.Score(terms, weights)));
            }

            var ranked = finalists.OrderByDescending(entry => entry.Score).ToArray();
            int nearBest = ranked.Take(8).Count(entry => ranked[0].Score - entry.Score <= 0.10);
            var selected = ranked[random.Next(Math.Max(1, nearBest))];
            return new Result(selected.Units, selected.Pv, selected.Capacity, selected.Score, skill, purpose, experience,
                composition, finalists.Count);
        }

        private static long MinimumPrice(int count, int capacity, bool needMech, bool needOther, long[] minimum)
        {
            if (count < 0 || capacity < count || count < (needMech ? 1 : 0) + (needOther ? 1 : 0)) return Impossible;
            if (needMech) return Math.Min(Impossible,
                minimum[0] + MinimumPrice(count - 1, capacity - 2, false, needOther, minimum));
            if (needOther) return Math.Min(Impossible, Math.Min(
                minimum[1] + MinimumPrice(count - 1, capacity - 2, false, false, minimum),
                minimum[2] + MinimumPrice(count - 1, capacity - 1, false, false, minimum)));
            if (count == 0) return 0;
            long full = Math.Min(minimum[0], minimum[1]), half = minimum[2];
            int fullCount = full < half ? Math.Min(count, capacity - count) : 0;
            return Math.Min(Impossible, fullCount * full + (count - fullCount) * half);
        }
    }
}
