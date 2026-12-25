using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AlphaStrike.Battlefield
{
    public enum CatalogDamageRange { Short, Medium, Long, Extreme }

    public sealed partial class LocalUnitDatabase
    {
        internal IEnumerable<string> BrowserClasses => variants.Values.Select(v => v.unitClass).Distinct().OrderBy(value => value);
        internal IEnumerable<string> BrowserTechnology => variants.Values.Select(v => v.metadata.techBase)
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().OrderBy(value => value);
        internal IEnumerable<string> BrowserMovementModes => variants.Values.SelectMany(v => v.movement ?? Array.Empty<Movement>())
            .Select(m => m.mode).Distinct().OrderBy(mode => mode);
        internal IEnumerable<(string Key, string Label)> BrowserEras =>
            calendar.Select(e => (e.id, $"{e.id} · {e.start}–{e.end}"));
        internal IEnumerable<(string Key, string Label)> BrowserFactions =>
            nativeFactions.Where(f => !disabled.Contains((DatabaseOverrides.Kind.Factions, $"mul:{f.Key}")))
                .Select(f => ($"mul:{f.Key}", EditorFactionLabel(f.Key))).OrderBy(f => f.Item2);

        internal IEnumerable<(string Key, string Label)> HistoricalFactions(int year) =>
            EraForYear(year) == null ? Enumerable.Empty<(string, string)>() :
                BrowserFactions.Where(faction => NativeFactionActivity(faction.Key, year) == true);

        internal string FactionSetupBlock(int? year, string faction)
        {
            if (!year.HasValue || EraForYear(year.Value) == null) return "Set a year covered by the MUL calendar.";
            if (!HasNativeFaction(faction)) return "Choose a faction for historical selection.";
            return NativeFactionActivity(faction, year.Value) switch
            {
                true => null,
                false => $"Selected faction was inactive in {year}.",
                _ => $"Selected faction’s activity in {year} is unverified."
            };
        }

        private static bool MatchesCard(Variant variant, CatalogUnit unit, UnitCatalogQuery filter, string[] required)
        {
            if (filter.TechnologyBase != null && !string.Equals(filter.TechnologyBase, variant.metadata.techBase, StringComparison.OrdinalIgnoreCase) ||
                filter.MinimumSize is int min && !(unit.Size >= min) || filter.MaximumSize is int max && !(unit.Size <= max))
                return false;

            if (filter.MovementMode != null || filter.MinimumMovement.HasValue)
            {
                bool found = false;
                foreach (var entry in variant.movement ?? Array.Empty<Movement>())
                {
                    if ((filter.MovementMode == null || entry.mode == filter.MovementMode) &&
                        (!filter.MinimumMovement.HasValue || entry.inches >= filter.MinimumMovement))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) return false;
            }

            if (!HasPrintedDamage(variant.card, CatalogDamageRange.Short, filter.ShortDamage.Min, filter.ShortDamage.Max) ||
                !HasPrintedDamage(variant.card, CatalogDamageRange.Medium, filter.MediumDamage.Min, filter.MediumDamage.Max) ||
                !HasPrintedDamage(variant.card, CatalogDamageRange.Long, filter.LongDamage.Min, filter.LongDamage.Max)) return false;
            if (filter.MinimumDamage is int minimumDamage &&
                !HasPrintedDamage(variant.card, filter.DamageRange, minimumDamage)) return false;
            if (!string.IsNullOrEmpty(filter.Search) && !Contains(unit.GroupName, filter.Search) &&
                !Contains(unit.Chassis, filter.Search) && !Contains(unit.Variant, filter.Search) &&
                !HasSua(variant.card, filter.Search, false)) return false;
            if (required != null)
                foreach (string tag in required)
                    if (!string.IsNullOrWhiteSpace(tag) && !HasSua(variant.card, tag.Trim(), true)) return false;
            return true;
        }

        internal bool MatchesEquipment(string id, UnitCatalogQuery filter, long? displayedPv)
        {
            if (!variants.TryGetValue(id, out var variant)) return false;
            var unit = Describe(variant);
            return (!filter.MinimumPv.HasValue || displayedPv >= filter.MinimumPv) &&
                (!filter.MaximumPv.HasValue || displayedPv <= filter.MaximumPv) && MatchesCard(variant, unit, filter, null);
        }

        private static bool HasPrintedDamage(Card card, CatalogDamageRange range, int? minimum, int? maximum = null)
        {
            if (card == null) return false;
            if (!minimum.HasValue && !maximum.HasValue) return true;
            bool Meets(Damage damage)
            {
                string raw = range switch
                {
                    CatalogDamageRange.Short => damage?.dmgS,
                    CatalogDamageRange.Medium => damage?.dmgM,
                    CatalogDamageRange.Long => damage?.dmgL,
                    _ => damage?.dmgE
                };
                if (raw == "0*") raw = "0";
                return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int value) &&
                    (!minimum.HasValue || value >= minimum) && (!maximum.HasValue || value <= maximum);
            }
            bool ArcMeets(AttackArc arc) => arc != null &&
                (Meets(arc.STD) || Meets(arc.CAP) || Meets(arc.SCAP) || Meets(arc.MSL));
            return Meets(card.dmg) || card.usesArcs &&
                (ArcMeets(card.frontArc) || ArcMeets(card.leftArc) || ArcMeets(card.rightArc) || ArcMeets(card.rearArc));
        }

        private static bool HasSua(Card card, string term, bool tag)
        {
            if (card == null) return false;
            bool Match(string[] codes)
            {
                foreach (var code in codes ?? Array.Empty<string>())
                {
                    if (!tag && Contains(code, term)) return true;
                    if (code == null) continue;
                    int start = 0;
                    while (start < code.Length)
                    {
                        int match = code.IndexOf(term, start, StringComparison.OrdinalIgnoreCase);
                        if (match < 0) break;
                        int end = match + term.Length;
                        if ((match == 0 || code[match - 1] is '(' or ',' or ' ') &&
                            (end == code.Length || !char.IsLetter(code[end]))) return true;
                        start = end;
                    }
                }
                return false;
            }
            return Match(card.specials) || Match(card.frontArc?.specials) || Match(card.leftArc?.specials) ||
                Match(card.rightArc?.specials) || Match(card.rearArc?.specials);
        }

        internal string BrowserCard(string id, UnitCatalogQuery context)
        {
            var variant = variants[id];
            var card = variant.card;
            var text = new StringBuilder(640);
            var eligibility = GetEligibility(id, context.ApplyCutoff);
            if (eligibility.CanDeploy) text.AppendLine(context.ApplyCutoff
                ? "<color=#D4A34F>Eligible for the default battle policy</color>"
                : "<color=#D4A34F>Eligible for unrestricted selection</color>");
            else
            {
                text.AppendLine("<color=#CF6464>Locked</color>");
                if (eligibility.ImplementationBlock is string implementation) text.AppendLine(Safe(implementation));
                if (eligibility.EraBlock is string cutoff) text.AppendLine(Safe(cutoff) + $" ({Policy.LatestIntroductionYear})");
                if (eligibility.PolicyBlock is string policy) text.AppendLine(Safe(policy));
                if (variant.unsupportedAbilities is { Length: > 0 })
                    text.Append("Unverified abilities · ").AppendLine(Safe(string.Join(", ", variant.unsupportedAbilities)));
            }
            text.AppendLine();
            text.AppendLine($"{Safe(variant.unitClass)} · {Safe(variant.metadata.techBase)} · {Number(variant.Year > 0 ? variant.Year : null)}");
            if (!string.IsNullOrWhiteSpace(variant.metadata.role)) text.Append("Role · ").AppendLine(Safe(variant.metadata.role));
            if (card != null)
            {
                text.AppendLine($"Card type {Safe(card.TP)}   {HudIcons.Mark(HudIcon.Score)} PV {Number(card.PV)}   {HudIcons.Mark(HudIcon.Size)} SZ {Number(card.SZ)}");
                text.AppendLine($"{HudIcons.Mark(HudIcon.Movement)} MV {Safe(card.MV)}   {HudIcons.Mark(HudIcon.Tmm)} TMM {Number(card.TMM)}");
                text.AppendLine($"{HudIcons.Mark(HudIcon.Armor)} Armor {Number(card.Arm)}   {HudIcons.Mark(HudIcon.Structure)} Structure {Number(card.Str)}");
                if (card.usesOV) text.AppendLine($"{HudIcons.Mark(HudIcon.Overheat)} OV {Number(card.OV)}");
                if (card.usesTh) text.AppendLine($"Threshold {Number(card.Th)}");
                text.AppendLine($"{HudIcons.Mark(HudIcon.Damage)} Damage · {(card.usesE ? "S / M / L / E" : "S / M / L")}");
                text.AppendLine(DamageLine(card.dmg, card.usesE));
                if (card.usesArcs)
                {
                    AddArc(text, "Front", card.frontArc);
                    AddArc(text, "Left", card.leftArc);
                    AddArc(text, "Right", card.rightArc);
                    AddArc(text, "Rear", card.rearArc);
                }
                text.AppendLine().AppendLine("<color=#D4A34F>Special unit abilities</color>");
                text.AppendLine(card.specials == null ? "Unknown" : card.specials.Length == 0 ? "None" : Safe(string.Join(", ", card.specials)));
            }
            else text.AppendLine("No Alpha Strike card in the source.");

            text.AppendLine().AppendLine("<color=#D4A34F>Historical availability</color>");
            if (context.Year.HasValue || context.Era != null || context.FactionId != null)
                text.Append("Current filter · ").AppendLine(StatusLabel(GetHistoricalAvailability(id, context.Year, context.Era, context.FactionId)));
            if (!history.TryGetValue(id, out var evidence) || !evidence.nativeKnown)
                text.AppendLine("No native MUL availability record.");
            else if (evidence.eraRows is not { Length: > 0 })
                text.AppendLine("The source has an empty native listing.");
            else
            {
                foreach (var period in calendar)
                {
                    var row = Array.Find(evidence.eraRows, item => item.era == period.id);
                    if (row?.factionIds is not { Length: > 0 }) continue;
                    bool preIntroduction = variant.Year > period.end;
                    text.Append(period.id).AppendLine(preIntroduction ? " · Source predates introduction" : "");
                    text.AppendLine(string.Join(", ", row.factionIds.Select(f => Safe(NativeFactionName(f) ?? $"MUL {f}"))));
                }
            }
            if (!string.IsNullOrEmpty(evidence?.weightedMatch))
                text.Append("Weighted source join · ").AppendLine(Safe(evidence.weightedMatch));
            text.Append("Listings are era-level. Exact extinction and reintroduction dates are unavailable.");
            return text.ToString();
        }

        internal static string Safe(string value) =>
            string.IsNullOrWhiteSpace(value) ? "—" : value.Replace('<', '‹').Replace('>', '›');

        private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "—";

        private static string DamageLine(Damage damage, bool extreme = true) =>
            $"{Safe(damage?.dmgS)} / {Safe(damage?.dmgM)} / {Safe(damage?.dmgL)}" + (extreme ? $" / {Safe(damage?.dmgE)}" : "");

        private static void AddArc(StringBuilder text, string title, AttackArc arc)
        {
            text.Append(title).AppendLine(" arc");
            if (arc == null) { text.AppendLine("—"); return; }
            text.Append("STD ").AppendLine(DamageLine(arc.STD));
            text.Append("CAP ").AppendLine(DamageLine(arc.CAP));
            text.Append("SCAP ").AppendLine(DamageLine(arc.SCAP));
            text.Append("MSL ").AppendLine(DamageLine(arc.MSL));
            if (arc.specials is { Length: > 0 }) text.AppendLine(Safe(string.Join(", ", arc.specials)));
        }

        private static string StatusLabel(HistoricalAvailability status) => status switch
        {
            HistoricalAvailability.ListedInEra => "Listed in the era",
            HistoricalAvailability.UnlistedInEra => "Unlisted in the era",
            HistoricalAvailability.BeforeIntroduction => "Before introduction",
            HistoricalAvailability.FactionInactive => "Faction inactive",
            HistoricalAvailability.ConflictingEvidence => "Conflicting evidence",
            _ => "Unknown"
        };
    }
}
