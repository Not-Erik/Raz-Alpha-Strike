using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicCatalog
    {
        public const int Schema = 1;
        public const string FileName = "strategic-mekhq-v1.json.gz";
        public int Version = Schema;
        public string Attribution, Revision;
        public SortedDictionary<string, string> Sources = new(StringComparer.Ordinal);
        public StrategicSystem[] Systems = Array.Empty<StrategicSystem>();
        public StrategicFaction[] Factions = Array.Empty<StrategicFaction>();

        public void Validate()
        {
            if (Version != Schema) throw new ArgumentException("Unsupported strategic database schema.");
            if (Systems == null || Factions == null) throw new ArgumentException("Missing strategic records.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var system in Systems)
            {
                if (system == null || string.IsNullOrWhiteSpace(system.Id) || !ids.Add(system.Id) ||
                    string.IsNullOrWhiteSpace(system.Name) || Math.Abs(system.X) > 100000 || Math.Abs(system.Y) > 100000 ||
                    double.IsNaN(system.X) || double.IsNaN(system.Y) || system.Facts == null)
                    throw new ArgumentException("Invalid or duplicate strategic system.");
                ValidateFacts(system.Facts);
            }
            ids.Clear();
            foreach (var faction in Factions)
            {
                if (faction == null || string.IsNullOrWhiteSpace(faction.Id) || !ids.Add(faction.Id) ||
                    string.IsNullOrWhiteSpace(faction.Name) || faction.Facts == null ||
                    faction.Rgb is < 0 or > 0xffffff)
                    throw new ArgumentException("Invalid or duplicate strategic faction.");
                ValidateFacts(faction.Facts);
            }
        }

        private static void ValidateFacts(StrategicFact[] facts)
        {
            var previous = 0;
            foreach (var fact in facts)
            {
                if (fact == null || fact.Date < previous || fact.Date != 0 && !StrategicDate.Valid(fact.Date) ||
                    string.IsNullOrWhiteSpace(fact.Key) || fact.Values == null || fact.Values.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException("Invalid or out-of-order strategic fact.");
                previous = fact.Date;
            }
        }
    }

    public enum StrategicEvidence { Source, Inferred, Procedural, Override }
    public enum StrategicOwnership { Unknown, Abandoned, Independent, Owned, Contested, Undiscovered, Unclaimed }

    public sealed class StrategicFact
    {
        public int Date, Body = -1;
        public string Key, Citation;
        public string[] Values = Array.Empty<string>();
        public StrategicEvidence Evidence;
        public string Value => Values.Length == 0 ? null : Values[0];
    }

    public sealed class StrategicSystem
    {
        public string Id, Name, Entry;
        public int? SucsId;
        public double X, Y;
        public int Q, R, Primary = -1;
        public bool Connector;
        public StrategicFact[] Facts = Array.Empty<StrategicFact>();
        private StrategicFact[] indexedFacts, ownershipFacts;

        public StrategicFact At(string key, int date, int body = -1)
        {
            for (var i = Facts.Length - 1; i >= 0; i--)
                if (Facts[i].Date <= date && Facts[i].Body == body && Facts[i].Key == key) return Facts[i];
            return null;
        }

        public string NameAt(int date) => At("name", date, Primary)?.Value ?? Name;
        public IEnumerable<string> Names => Facts.Where(f => f.Key == "alias" || f.Key == "name" && f.Body == Primary)
            .SelectMany(f => f.Values).Prepend(Name).Distinct(StringComparer.OrdinalIgnoreCase);

        public (StrategicOwnership State, string[] Owners) Ownership(int date)
        {
            if (Connector) return (StrategicOwnership.Unknown, Array.Empty<string>());
            if (!ReferenceEquals(indexedFacts, Facts))
            {
                ownershipFacts = Facts.Where(f => f.Key == "faction").ToArray();
                indexedFacts = Facts;
            }
            var owners = new SortedSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<int>();
            for (var i = ownershipFacts.Length - 1; i >= 0; i--)
            {
                var fact = ownershipFacts[i];
                if (fact.Date <= date && seen.Add(fact.Body)) owners.UnionWith(fact.Values);
            }
            var abandoned = owners.Remove("ABN");
            var undiscovered = owners.Remove("UND");
            var none = owners.Remove("NONE");
            var state = owners.Count switch
            {
                > 1 => StrategicOwnership.Contested,
                1 => owners.Contains("IND") ? StrategicOwnership.Independent : StrategicOwnership.Owned,
                _ => abandoned ? StrategicOwnership.Abandoned : undiscovered ? StrategicOwnership.Undiscovered :
                    none ? StrategicOwnership.Unclaimed : StrategicOwnership.Unknown
            };
            return (state, owners.ToArray());
        }

        public StrategicFact Rating(string key, int date, bool procedural = false)
        {
            if (Connector || key is not ("wealth" or "technology" or "industry")) return null;
            var explicitValue = At(key, date, Primary);
            if (explicitValue != null) return explicitValue;
            var grade = At("socioIndustrial", date, Primary);
            var parts = grade?.Value?.Split('-');
            var index = key == "technology" ? 0 : 1;
            if (key != "wealth" && parts?.Length == 5 && parts[index].Length == 1 &&
                parts[index][0] is >= 'A' and <= 'F')
                return new StrategicFact { Key = key, Date = grade.Date, Body = Primary, Citation = "MekHQ socio-industrial grade",
                    Evidence = StrategicEvidence.Inferred, Values = new[] { Math.Max(1, 5 - (parts[index][0] - 'A')).ToString(CultureInfo.InvariantCulture) } };
            if (!procedural) return null;
            uint hash = 2166136261;
            unchecked { foreach (var ch in Id + ":" + key) hash = (hash ^ ch) * 16777619; }
            return new StrategicFact { Key = key, Body = Primary, Evidence = StrategicEvidence.Procedural,
                Values = new[] { (1 + hash % 5).ToString(CultureInfo.InvariantCulture) } };
        }
    }

    public sealed class StrategicFaction
    {
        public string Id, Name, ExistingId, HistoryId, Capital, CapitalSystemId, Entry;
        public string[] MulIds = Array.Empty<string>();
        public int? Rgb;
        public StrategicFact[] Facts = Array.Empty<StrategicFact>();
        public string ValueAt(string key, int date, string fallback) =>
            Facts.LastOrDefault(f => f.Key == key && f.Date <= date)?.Value ?? fallback;
    }

    public static class StrategicDate
    {
        public static int Parse(string text)
        {
            if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date.Year * 10000 + date.Month * 100 + date.Day;
            return 0;
        }

        public static bool Valid(int date)
        {
            // Catalog validation checks every dated fact. Avoid formatting and parsing each integer.
            int year = date / 10000, month = date / 100 % 100, day = date % 100;
            return year is >= 1 and <= 9999 && month is >= 1 and <= 12 &&
                day >= 1 && day <= DateTime.DaysInMonth(year, month);
        }
        public static string Label(int date) => FormattableString.Invariant($"{date / 10000:0000}-{date / 100 % 100:00}-{date % 100:00}");
    }

    public static class StrategicHex
    {
        public const double Pitch = 10;
        public static readonly double RootThree = Math.Sqrt(3);
        public static readonly (int Q, int R)[] Directions = { (1, 0), (0, 1), (-1, 1), (-1, 0), (0, -1), (1, -1) };
        public static (double X, double Y) Center(int q, int r) => (Pitch * RootThree * q / 2, Pitch * (r + q / 2d));

        public static (int Q, int R) Cell(double x, double y)
        {
            var q = 2 * x / (Pitch * RootThree);
            var r = y / Pitch - q / 2;
            var s = -q - r;
            var qi = (int)Math.Floor(q + .5);
            var ri = (int)Math.Floor(r + .5);
            var si = (int)Math.Floor(s + .5);
            var dq = Math.Abs(qi - q);
            var dr = Math.Abs(ri - r);
            var ds = Math.Abs(si - s);
            if (dq >= dr && dq >= ds) qi = -ri - si;
            else if (dr >= ds) ri = -qi - si;
            return (qi, ri);
        }

        public static (int Q, int R) NearestFree(double x, double y, ISet<(int Q, int R)> occupied)
        {
            var origin = Cell(x, y);
            if (!occupied.Contains(origin)) return origin;
            var best = origin;
            var bestDistance = double.PositiveInfinity;
            var center = Center(origin.Q, origin.R);
            var snap = Math.Sqrt(Squared(x, y, center.X, center.Y));
            for (var ring = 1; ; ring++)
            {
                for (var dq = -ring; dq <= ring; dq++)
                for (var dr = -ring; dr <= ring; dr++)
                {
                    if (Math.Max(Math.Max(Math.Abs(dq), Math.Abs(dr)), Math.Abs(dq + dr)) != ring) continue;
                    var candidate = (Q: origin.Q + dq, R: origin.R + dr);
                    if (occupied.Contains(candidate)) continue;
                    var point = Center(candidate.Q, candidate.R);
                    var distance = Squared(x, y, point.X, point.Y);
                    if (distance < bestDistance || distance == bestDistance && candidate.CompareTo(best) < 0)
                        (best, bestDistance) = (candidate, distance);
                }
                if (Pitch * RootThree / 2 * (ring + 1) - snap > Math.Sqrt(bestDistance)) return best;
            }
        }

        public static double Squared(double x, double y, double otherX, double otherY) =>
            (x - otherX) * (x - otherX) + (y - otherY) * (y - otherY);
    }
}
