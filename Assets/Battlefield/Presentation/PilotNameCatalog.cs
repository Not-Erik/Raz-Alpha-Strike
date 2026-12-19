using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using Random = System.Random;

namespace AlphaStrike.Battlefield
{
    internal sealed class PilotNameCatalog
    {
        internal enum Pool { Background, Faction, Unrestricted }

        [Serializable]
        internal sealed class Culture
        {
            public string id, locale, portrait, order;
            public string[] masculine, feminine, neutral, surnames, masculineSurnames, feminineSurnames;
        }

        [Serializable]
        internal sealed class Profile
        {
            public string[] aliases, cultures;
            public string prefix;
            public bool clan;
            public int[] weights;
        }

        [Serializable]
        internal sealed class CanonSurname
        {
            public string id, surname, faction, culture, period, branch, source;
            public string[] blockedGiven;
            public int firstYear, lastYear, weight;
            public bool bloodname;

            internal bool IsInPeriod(int year) => year >= firstYear && year <= lastYear;
        }

        internal readonly struct Bloodright
        {
            internal readonly string HouseId, Branch;
            internal readonly bool EligibleLineage, WonTrial;

            internal Bloodright(string houseId, string branch, bool eligibleLineage, bool wonTrial) =>
                (HouseId, Branch, EligibleLineage, WonTrial) = (houseId, branch, eligibleLineage, wonTrial);
        }

        [Serializable] private sealed class Names { public int version; public Culture[] cultures; public string[] callsigns; }
        [Serializable] private sealed class Canon { public int version; public CanonSurname[] surnames; public string[] blockedMononyms; }
        [Serializable] private sealed class PortraitWeights { public string id; public int[] skin; }

        [Serializable]
        private sealed class Rules
        {
            public int version, ordinarySurnameWeight, accentMatchWeight, accentVarietyWeight;
            public Profile defaultProfile;
            public Profile[] profiles;
            public int[] givenWeights, lightHair, deepHair;
            public string[] skinPalette, hairPalette, lighterSkins;
            public PortraitWeights[] portraits;
        }

        private readonly Names names = Load<Names>("PilotNames");
        private readonly Canon canon = Load<Canon>("PilotCanon");
        private readonly Rules rules = Load<Rules>("PilotGenerationRules");
        private readonly Dictionary<string, Culture> cultures;
        private readonly Dictionary<string, int[]> palettes;
        private readonly Dictionary<string, CanonSurname> houses;
        private readonly HashSet<string> mononyms;
        private readonly Dictionary<string, HashSet<string>> protectedNames;
        private static PilotNameCatalog shared;

        internal static PilotNameCatalog Shared => shared ??= new PilotNameCatalog();
        internal IReadOnlyList<Culture> Cultures => names.cultures;
        internal IReadOnlyList<string> Callsigns => names.callsigns;
        internal IReadOnlyList<CanonSurname> CanonSurnames => canon.surnames;
        internal int OrdinarySurnameWeight => rules.ordinarySurnameWeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => shared = null;

        private PilotNameCatalog()
        {
            if (names.version != 1 || canon.version != 1 || rules.version != 1)
                throw new InvalidOperationException("Unsupported pilot generation data version.");
            cultures = names.cultures.ToDictionary(c => c.id, StringComparer.Ordinal);
            palettes = rules.portraits.ToDictionary(p => p.id, p => p.skin, StringComparer.Ordinal);
            houses = canon.surnames.ToDictionary(s => s.id, StringComparer.Ordinal);
            ValidateWeights(rules.givenWeights, 3);
            ValidateWeights(rules.lightHair, rules.hairPalette.Length);
            ValidateWeights(rules.deepHair, rules.hairPalette.Length);
            foreach (var palette in palettes.Values) ValidateWeights(palette, rules.skinPalette.Length);
            foreach (var profile in rules.profiles.Append(rules.defaultProfile))
            {
                ValidateWeights(profile.weights, 3);
                if (profile.cultures.Any(id => !cultures.ContainsKey(id)))
                    throw new InvalidOperationException("Pilot generation references an unknown cultural pool.");
            }
            if (rules.ordinarySurnameWeight <= 0 || rules.accentMatchWeight < 0 ||
                rules.accentVarietyWeight < 0 || rules.accentMatchWeight + rules.accentVarietyWeight == 0 ||
                names.cultures.Any(culture => !palettes.ContainsKey(culture.portrait)))
                throw new InvalidOperationException("Pilot generation contains invalid weights or portrait profiles.");
            mononyms = canon.blockedMononyms.Select(Fold).ToHashSet(StringComparer.Ordinal);
            protectedNames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var surname in canon.surnames)
            {
                var key = Fold(surname.surname);
                if (!protectedNames.TryGetValue(key, out var given))
                    protectedNames.Add(key, given = new HashSet<string>(StringComparer.Ordinal));
                foreach (var reserved in surname.blockedGiven) given.Add(Fold(reserved));
            }
            foreach (var culture in names.cultures)
            {
                culture.surnames = WithoutCanon(culture.surnames);
                culture.masculineSurnames = WithoutCanon(culture.masculineSurnames);
                culture.feminineSurnames = WithoutCanon(culture.feminineSurnames);
                if (culture.surnames.Length == 0)
                    culture.surnames = culture.masculineSurnames.Concat(culture.feminineSurnames).Distinct().ToArray();
            }
        }

        private static void ValidateWeights(int[] weights, int count)
        {
            if (weights == null || weights.Length != count || weights.Any(weight => weight < 0) || weights.Sum() == 0)
                throw new InvalidOperationException("Invalid pilot generation weight table.");
        }

        private string[] WithoutCanon(string[] values) => values.Where(value => !protectedNames.ContainsKey(Fold(value))).ToArray();

        private static T Load<T>(string key)
        {
            var resource = Resources.Load<TextAsset>(key);
            if (resource == null) throw new InvalidOperationException($"Missing pilot generation resource {key}.");
            return JsonUtility.FromJson<T>(resource.text);
        }

        internal Culture Background(Random random, string existing = null) =>
            existing != null && cultures.TryGetValue(existing, out var known) ? known : Choose(names.cultures, random);

        internal Profile FactionProfile(string faction)
        {
            string label = FactionKey(faction);
            return rules.profiles.FirstOrDefault(p => p.aliases.Any(alias => Same(alias, label)) ||
                !string.IsNullOrEmpty(p.prefix) && label.StartsWith(p.prefix, StringComparison.OrdinalIgnoreCase)) ?? rules.defaultProfile;
        }

        internal Pool SelectPool(Random random, Profile profile) => (Pool)Weighted(profile.weights, random);

        internal (Culture Culture, Pool Pool) NamingCulture(Random random, Culture background, Profile profile)
        {
            Pool source = SelectPool(random, profile);
            if (source == Pool.Background) return (background, source);
            var pool = profile.cultures;
            // A faction without its own distribution uses the world pool for that draw.
            return (source == Pool.Faction && pool.Length != 0 ? cultures[Choose(pool, random)] : Choose(names.cultures, random), source);
        }

        internal string Name(Random random, Culture background, string faction, int year, Bloodright right = default)
        {
            var profile = FactionProfile(faction);
            var culture = NamingCulture(random, background, profile).Culture;
            int category = Weighted(rules.givenWeights, random);
            if (category == 2 && culture.neutral.Length == 0) category = random.Next(2);
            var givenPool = category == 0 ? culture.masculine : category == 1 ? culture.feminine : culture.neutral;
            string given = Choose(givenPool, random);
            if (profile.clan)
            {
                var house = AwardedBloodname(faction, year, right);
                if (IsReserved(given)) given = givenPool.First(name => !IsReserved(name));
                return house == null ? given : $"{given} {house.surname}";

                bool IsReserved(string value) => mononyms.Contains(Fold(value)) ||
                    house != null && Reserved(value, house.surname);
            }

            var surnames = category == 0 && culture.masculineSurnames.Length > 0 ? culture.masculineSurnames :
                category == 1 && culture.feminineSurnames.Length > 0 ? culture.feminineSurnames : culture.surnames;
            var prominent = canon.surnames.Where(s => !s.bloodname && s.weight > 0 && s.IsInPeriod(year) &&
                (s.culture == culture.id || Same(s.faction, FactionKey(faction))) && !Reserved(given, s.surname)).ToArray();
            int ordinary = surnames.Length * rules.ordinarySurnameWeight;
            int roll = random.Next(ordinary + prominent.Sum(s => s.weight));
            string surname;
            if (roll < ordinary)
            {
                int index = roll / rules.ordinarySurnameWeight;
                surname = surnames[index];
                if (culture.order == "doubleSurname" && surnames.Length > 1)
                {
                    string second = surnames[(index + 1 + random.Next(surnames.Length - 1)) % surnames.Length];
                    if (given.Length + surname.Length + second.Length + 2 <= 44) surname += " " + second;
                }
            }
            else
            {
                roll -= ordinary;
                int index = 0;
                while (roll >= prominent[index].weight) roll -= prominent[index++].weight;
                surname = prominent[index].surname;
            }
            return culture.order == "surnameFirst" ? $"{surname} {given}" : $"{given} {surname}";
        }

        internal CanonSurname AwardedBloodname(string faction, int year, Bloodright right)
        {
            if (!right.EligibleLineage || !right.WonTrial || string.IsNullOrWhiteSpace(right.Branch) ||
                !FactionProfile(faction).clan || right.HouseId == null || !houses.TryGetValue(right.HouseId, out var house) ||
                !house.bloodname || house.branch == "blocked" || !house.IsInPeriod(year) || !Same(house.faction, FactionKey(faction)))
                return null;
            return house.branch == "any" || Same(house.branch, right.Branch) ? house : null;
        }

        internal bool Reserved(string given, string surname)
        {
            if (!protectedNames.TryGetValue(Fold(surname), out var blocked)) return false;
            if (blocked.Contains(Fold(given))) return true;
            int separator = given.IndexOfAny(new[] { ' ', '-' });
            return separator > 0 && blocked.Contains(Fold(given[..separator]));
        }

        internal string Callsign(Random random) => Choose(names.callsigns, random);

        internal string PortraitColor(string layer, string skin, string hair, Culture background, Random random)
        {
            if (layer == "tint:skin")
                return rules.skinPalette[Weighted(palettes[background?.portrait ?? "balanced"], random)];
            if (layer == "tint:hairPrimary")
                return rules.hairPalette[Weighted(rules.lighterSkins.Contains(skin) ? rules.lightHair : rules.deepHair, random)];
            if (layer is "tint:hairSecondary" or "tint:hairTertiary")
                return random.Next(rules.accentMatchWeight + rules.accentVarietyWeight) < rules.accentMatchWeight ? hair :
                    rules.hairPalette[Weighted(rules.lightHair, random)];
            return null;
        }

        private static string FactionKey(string faction)
        {
            // Native MUL labels can append an abbreviation in parentheses.
            string label = faction?.Trim() ?? "";
            int suffix = label.LastIndexOf(" (", StringComparison.Ordinal);
            return suffix >= 0 && label.EndsWith(")", StringComparison.Ordinal) ? label[..suffix] : label;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        private static T Choose<T>(T[] options, Random random) => options[random.Next(options.Length)];

        private static int Weighted(int[] weights, Random random)
        {
            int roll = random.Next(weights.Sum()), index = 0;
            while (roll >= weights[index]) roll -= weights[index++];
            return index;
        }

        private static string Fold(string value)
        {
            var key = new StringBuilder(value.Length);
            foreach (char c in value.Normalize(NormalizationForm.FormD))
                if (char.IsLetterOrDigit(c)) key.Append(char.ToLower(c, CultureInfo.InvariantCulture));
            return key.ToString();
        }
    }
}
