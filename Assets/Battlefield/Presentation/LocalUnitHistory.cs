using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public enum HistoricalAvailability { Unknown, ListedInEra, UnlistedInEra, BeforeIntroduction, FactionInactive, ConflictingEvidence }

    public sealed class UnitCatalogQuery
    {
        public string Search { get; set; }
        public string Chassis { get; set; }
        public string Variant { get; set; }
        public string UnitClass { get; set; }
        public string TechnologyBase { get; set; }
        public int? MinimumSize { get; set; }
        public int? MaximumSize { get; set; }
        public string MovementMode { get; set; }
        public int? MinimumMovement { get; set; }
        public CatalogDamageRange DamageRange { get; set; }
        public int? MinimumDamage { get; set; }
        public (int? Min, int? Max) ShortDamage, MediumDamage, LongDamage;
        public string RequiredSua { get; set; }
        public int? MinimumPv { get; set; }
        public int? MaximumPv { get; set; }
        public int? IntroducedBy { get; set; }
        public int? Year { get; set; }
        public string Era { get; set; }
        public string FactionId { get; set; }
        public HistoricalAvailability? Availability { get; set; }
        public bool PlayableOnly { get; set; }
        public bool ApplyCutoff { get; set; } = true;
    }

    public readonly struct CatalogUnit
    {
        public string Id { get; }
        public string ChassisId { get; }
        public string GroupName { get; }
        public string Chassis { get; }
        public string Variant { get; }
        public string UnitClass { get; }
        public int? Size { get; }
        public int? Pv { get; }
        public int? IntroductionYear { get; }
        internal string VisualSource { get; }
        internal string Movement { get; }

        internal CatalogUnit(string id, string chassisId, string groupName, string chassis, string variant, string unitClass,
            int? size, int? pv, int? year, string visualSource = null, string movement = null)
        {
            Id = id;
            ChassisId = chassisId;
            GroupName = groupName;
            Chassis = chassis;
            Variant = variant;
            UnitClass = unitClass;
            Size = size;
            Pv = pv;
            IntroductionYear = year;
            VisualSource = visualSource;
            Movement = movement;
        }
    }

    public sealed partial class LocalUnitDatabase
    {
        [Serializable] private sealed class Calendar
        {
            public Era[] eras;
        }

        [Serializable] private sealed class Era
        {
            public string id;
            public int start, end;
        }

        [Serializable] private sealed class CatalogAvailability
        {
            public string variantId, weightedMatch;
            public bool nativeKnown;
            public EraMembership[] eraRows;
            public Dictionary<string, Dictionary<string, int[]>> weightedByEra { get; set; }
        }

        [Serializable] private sealed class EraMembership
        {
            public string era;
            public int[] factionIds;
        }

        [Serializable] private sealed class NativeFactions
        {
            public NativeFaction[] factions;
        }

        [Serializable] private sealed class NativeFaction
        {
            public int id;
            public string name;
        }

        [Serializable] private sealed class FactionHistory
        {
            public string id, name;
            public int[] mulIds;
            public ActivePeriod[] periods;
        }

        [Serializable] private sealed class ActivePeriod
        {
            public int start, end;
        }

        private const int MercenaryFactionId = 34;
        internal const string MercenaryFactionKey = "mul:34";
        private readonly Dictionary<string, int> mercenaryEarliestListing = new(StringComparer.Ordinal);
        private readonly Era[] calendar;
        private readonly Dictionary<string, CatalogAvailability> history = new(StringComparer.Ordinal);
        private readonly Dictionary<int, string> nativeFactions = new();
        private readonly Dictionary<int, FactionHistory> exactNativeHistories = new();
        private readonly HashSet<string> nativeFederatedEras = new(StringComparer.Ordinal);
        private const string FederatedCommonwealth = "mul:84";
        private readonly Dictionary<string, FactionHistory> factionHistory = new(StringComparer.OrdinalIgnoreCase);

        private static Era[] LoadCalendar()
        {
            var asset = Resources.Load<TextAsset>("MulEraCalendar");
            if (asset == null) throw new InvalidOperationException("Missing MUL era calendar.");
            var eras = JsonUtility.FromJson<Calendar>(asset.text)?.eras;
            if (eras == null || eras.Length == 0) throw new InvalidDataException("Missing MUL eras.");
            return eras;
        }

        private void IndexHistory(Snapshot snapshot)
        {
            foreach (var faction in snapshot.nativeAvailability?.factions ?? Array.Empty<NativeFaction>())
            {
                if (faction == null || !nativeFactions.TryAdd(faction.id, faction.name))
                    throw new InvalidDataException("Invalid or duplicate native faction.");
            }

            foreach (var faction in snapshot.historyFactions ?? Array.Empty<FactionHistory>())
            {
                if (string.IsNullOrEmpty(faction?.id) || !factionHistory.TryAdd(faction.id, faction))
                    throw new InvalidDataException("Invalid or duplicate historical faction.");
            }

            foreach (var native in nativeFactions)
            {
                FactionHistory exact = null;
                foreach (var candidate in factionHistory.Values)
                {
                    if (Array.IndexOf(candidate.mulIds ?? Array.Empty<int>(), native.Key) < 0 ||
                        !MatchesNativeName(candidate.name, native.Value)) continue;
                    if (exact != null)
                    {
                        exact = null;
                        break;
                    }
                    exact = candidate;
                }
                if (exact != null) exactNativeHistories.Add(native.Key, exact);
            }

            foreach (var row in snapshot.availability ?? Array.Empty<CatalogAvailability>())
            {
                if (row?.variantId == null || !variants.ContainsKey(row.variantId) || !history.TryAdd(row.variantId, row))
                    throw new InvalidDataException("Invalid or duplicate unit availability reference.");
                RetainMarketWeights(row);
                int introduced = variants[row.variantId].Year;
                if (!row.nativeKnown || introduced <= 0) continue;
                foreach (var period in row.eraRows ?? Array.Empty<EraMembership>())
                {
                    if (period?.era != null && Array.IndexOf(period.factionIds ?? Array.Empty<int>(), 84) >= 0)
                        nativeFederatedEras.Add(period.era);
                    if (period?.era == null || Array.IndexOf(period.factionIds ?? Array.Empty<int>(), MercenaryFactionId) < 0) continue;
                    if (!mercenaryEarliestListing.TryGetValue(period.era, out int earliest) || introduced < earliest)
                        mercenaryEarliestListing[period.era] = introduced;
                }
            }
        }

        private bool MatchesNativeName(string historical, string native)
        {
            if (string.Equals(historical, native, StringComparison.OrdinalIgnoreCase)) return true;
            // MUL appends parent faction codes, for example "Marik-Stewart Commonwealth (FWL)".
            if (historical == null || native == null || !native.StartsWith(historical + " (", StringComparison.OrdinalIgnoreCase) ||
                !native.EndsWith(")", StringComparison.Ordinal)) return false;
            string parent = native.Substring(historical.Length + 2, native.Length - historical.Length - 3);
            return factionHistory.ContainsKey(parent);
        }

        internal bool? NativeFactionActivity(string key, int year)
        {
            if (key != null && disabled.Contains((DatabaseOverrides.Kind.Factions, key))) return false;
            if (!HasNativeFaction(key)) return null;
            int id = int.Parse(key.AsSpan(4));
            // Mercenary is a native availability list, with no polity dates in the export.
            if (id == MercenaryFactionId && string.Equals(NativeFactionName(id), "Mercenary", StringComparison.OrdinalIgnoreCase))
            {
                string era = EraForYear(year);
                return era != null && mercenaryEarliestListing.TryGetValue(era, out int earliest) && earliest <= year ? true : null;
            }
            return exactNativeHistories.TryGetValue(id, out var faction) ? FactionActivity(faction, year, year) : null;
        }

        public string EraForYear(int year) => Array.Find(calendar, entry => year >= entry.start && year <= entry.end)?.id;

        internal HashSet<string> PlayableFactionIds(int year)
        {
            var era = EraForYear(year);
            var result = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in history.Values)
            {
                if (!row.nativeKnown || variants[row.variantId].Year > year || !GetEligibility(row.variantId).CanDeploy)
                    continue;
                var period = Array.Find(row.eraRows ?? Array.Empty<EraMembership>(), entry => entry.era == era);
                foreach (int id in period?.factionIds ?? Array.Empty<int>()) result.Add($"mul:{id}");
            }
            if (FederatedFallback(era, year) && result.Any(key => FederatedParent(key, year)))
                result.Add(FederatedCommonwealth);
            return result;
        }

        // Only a missing faction-wide list permits the union. An individual omission in a
        // populated FC list remains an omission, even if one of the parent lists contains it.
        private bool FederatedFallback(string era, int year) =>
            era != null && !nativeFederatedEras.Contains(era) && NativeFactionActivity(FederatedCommonwealth, year) == true;

        private bool FederatedParent(string key, int year) =>
            key is "mul:29" or "mul:60" && NativeFactionActivity(key, year) == true;

        public string NativeFactionName(int id) => nativeFactions.GetValueOrDefault(id);

        internal string NativeFactionLabel(string key) =>
            HasNativeFaction(key) ? NativeFactionName(int.Parse(key.AsSpan(4))) : null;

        internal bool HasNativeFaction(string key) => key != null && key.StartsWith("mul:", StringComparison.Ordinal) &&
            int.TryParse(key.AsSpan(4), out int id) && nativeFactions.ContainsKey(id);

        public IEnumerable<string> RecordedEras(string id, string factionId = null)
        {
            foreach (var period in calendar)
                if (GetHistoricalAvailability(id, era: period.id, factionId: factionId) == HistoricalAvailability.ListedInEra)
                    yield return period.id;
        }

        public IEnumerable<CatalogUnit> Query(UnitCatalogQuery filter)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            var status = filter.Availability;
            if (!status.HasValue && (filter.Year.HasValue || filter.Era != null || filter.FactionId != null))
                status = HistoricalAvailability.ListedInEra;
            var required = filter.RequiredSua?.Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var variant in variants.Values)
            {
                var unit = Describe(variant);
                if (!MatchesCard(variant, unit, filter, required)) continue;
                if (!Contains(unit.Chassis, filter.Chassis) || !Contains(unit.Variant, filter.Variant) ||
                    filter.UnitClass != null && !string.Equals(filter.UnitClass, unit.UnitClass, StringComparison.OrdinalIgnoreCase) ||
                    filter.MinimumPv is int min && !(unit.Pv >= min) ||
                    filter.MaximumPv is int max && !(unit.Pv <= max) ||
                    filter.IntroducedBy is int latest && !(unit.IntroductionYear <= latest) ||
                    filter.PlayableOnly && !GetEligibility(unit.Id, filter.ApplyCutoff).CanDeploy)
                    continue;
                if (!status.HasValue || GetHistoricalAvailability(unit.Id, filter.Year, filter.Era, filter.FactionId) == status)
                    yield return unit;
            }
        }

        private static bool Contains(string value, string query) =>
            string.IsNullOrEmpty(query) || value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        internal bool TryDescribe(string id, out CatalogUnit card)
        {
            if (id != null && variants.TryGetValue(id, out var variant))
            {
                card = Describe(variant);
                return true;
            }
            card = default;
            return false;
        }

        private CatalogUnit Describe(Variant variant) => new(variant.id, variant.chassisId, chassis[variant.chassisId].name,
            variant.metadata.chassis, variant.metadata.model, variant.unitClass, variant.card?.SZ, variant.card?.PV,
            variant.Year > 0 ? variant.Year : null, variant.visualSource,
            variant.movement?.FirstOrDefault(mode => mode.primary)?.mode);

        public HistoricalAvailability GetHistoricalAvailability(string id, int? year = null, string era = null, string factionId = null)
        {
            if (factionId != null && disabled.Contains((DatabaseOverrides.Kind.Factions, factionId)))
                return HistoricalAvailability.FactionInactive;
            if (id == null || !variants.TryGetValue(id, out var variant) || variant.Year <= 0)
                return HistoricalAvailability.Unknown;
            if (year < variant.Year) return HistoricalAvailability.BeforeIntroduction;
            if (year.HasValue)
            {
                string yearEra = EraForYear(year.Value);
                if (yearEra == null || era != null && !string.Equals(yearEra, era, StringComparison.OrdinalIgnoreCase))
                    return HistoricalAvailability.Unknown;
                era = yearEra;
            }

            var evidence = history.GetValueOrDefault(id);
            if (era != null)
            {
                var period = Array.Find(calendar, entry => string.Equals(entry.id, era, StringComparison.OrdinalIgnoreCase));
                return period == null ? HistoricalAvailability.Unknown :
                    CheckEra(variant, evidence, period, factionId, year);
            }

            var fallback = HistoricalAvailability.Unknown;
            foreach (var period in calendar)
            {
                var status = CheckEra(variant, evidence, period, factionId, null);
                if (status == HistoricalAvailability.ListedInEra) return status;
                if (status == HistoricalAvailability.UnlistedInEra) fallback = status;
            }
            return fallback;
        }

        private HistoricalAvailability CheckEra(Variant variant, CatalogAvailability evidence, Era era, string factionId, int? year)
        {
            int? faction = null;
            if (factionId != null)
            {
                if (factionId.StartsWith("mul:", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(factionId.AsSpan(4), out int mul) && nativeFactions.ContainsKey(mul))
                {
                    if (exactNativeHistories.TryGetValue(mul, out var exact) &&
                        FactionActivity(exact, year ?? Math.Max(era.start, variant.Year), year ?? era.end) == false)
                        return HistoricalAvailability.FactionInactive;
                    faction = mul;
                }
                else if (factionHistory.TryGetValue(factionId, out var named))
                {
                    int from = year ?? Math.Max(era.start, variant.Year);
                    int to = year ?? era.end;
                    var activity = FactionActivity(named, from, to);
                    if (activity == false) return HistoricalAvailability.FactionInactive;
                    if (activity != true || named.mulIds is not { Length: 1 } ||
                        !exactNativeHistories.TryGetValue(named.mulIds[0], out var mapped) || mapped != named)
                        return HistoricalAvailability.Unknown;
                    faction = named.mulIds[0];
                }
                else return HistoricalAvailability.Unknown;
            }

            var membership = Array.Find(evidence?.eraRows ?? Array.Empty<EraMembership>(), row => row.era == era.id);
            var ids = membership?.factionIds ?? Array.Empty<int>();
            bool listed = faction.HasValue ? Array.IndexOf(ids, faction.Value) >= 0 : ids.Length != 0;
            if (era.end < variant.Year)
                return listed ? HistoricalAvailability.ConflictingEvidence : HistoricalAvailability.BeforeIntroduction;
            if (evidence?.nativeKnown != true) return HistoricalAvailability.Unknown;
            if (!listed && faction == 84 && year is int date && FederatedFallback(era.id, date))
                listed = ids.Any(id => id is 29 or 60 && FederatedParent($"mul:{id}", date));
            return listed ? HistoricalAvailability.ListedInEra : HistoricalAvailability.UnlistedInEra;
        }

        // Open starts do not establish when a named faction first existed.
        private static bool? FactionActivity(FactionHistory faction, int from, int to)
        {
            if (faction.periods is not { Length: > 0 }) return null;
            bool unknown = false;
            foreach (var period in faction.periods)
            {
                if (period.end > 0 && period.end < from || period.start > to) continue;
                if (period.start > 0) return true;
                unknown = true;
            }
            return unknown ? null : false;
        }

        public bool TryCreateHistoricalDefinition(string id, int skill, int year, string factionId,
            out UnitDefinition definition, out string reason, bool applyCutoff = true, string network = null)
        {
            definition = null;
            reason = GetEligibility(id, applyCutoff).Block;
            if (reason != null) return false;
            var availability = GetHistoricalAvailability(id, year, factionId: factionId);
            if (string.IsNullOrEmpty(factionId) || availability != HistoricalAvailability.ListedInEra)
            {
                reason = string.IsNullOrEmpty(factionId) ? "Select an evidenced faction." : $"Historical availability: {availability}.";
                return false;
            }
            return TryCreateDefinition(id, skill, out definition, out reason, network, applyCutoff);
        }
    }
}
