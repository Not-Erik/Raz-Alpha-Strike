using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal static class PilotRandomizer
    {
        internal static Random CreateRandom() => new(Guid.NewGuid().GetHashCode());
        internal static string Name(Random random, PilotNameCatalog.Culture background, string faction, int year) =>
            PilotNameCatalog.Shared.Name(random, background, faction, year);
        internal static string Callsign(Random random) => PilotNameCatalog.Shared.Callsign(random);
        internal static PortraitLayerChoice[] Portrait(Random random, PilotNameCatalog.Culture background = null,
            string factionBorn = null, bool rollAnimalEars = false) =>
            PortraitCatalog.Shared.Normalize(null, random, background, factionBorn, rollAnimalEars);

        internal static BattlePilot NewPilot(Random random, string origin, string faction, int year,
            int skill = 4, AbilityTag[] abilities = null, bool randomizeIdentity = true, bool rollAnimalEars = false)
        {
            origin = PortraitCollection.CanonicalBirthplace(origin);
            var background = randomizeIdentity ? PilotNameCatalog.Shared.Background(random) : null;
            return new BattlePilot(Guid.NewGuid(), randomizeIdentity ? Name(random, background, faction, year) : "",
                randomizeIdentity ? Callsign(random) : "", skill, abilities,
                randomizeIdentity ? Portrait(random, background, origin, rollAnimalEars) : PortraitCatalog.Shared.Normalize(null),
                origin, background?.id);
        }

        internal static AbilityTag[] Training(Random random, int skill, Func<AbilityTag[], bool> isLegal)
        {
            var limits = PilotRules.TrainingLimits(skill);
            if (limits.Abilities == 0) return Array.Empty<AbilityTag>();
            var candidates = PilotRules.SupportedAbilities
                .Concat(Enumerable.Range(2, 3).SelectMany(i => new[] { $"Lucky ({i})", $"Float Like a Butterfly ({i})" }))
                .Select(PilotRules.Tag).ToList();
            var picked = new List<AbilityTag>();
            int target = random.Next(1, limits.Abilities + 1);
            while (candidates.Count > 0 && picked.Count < target)
            {
                int index = random.Next(candidates.Count);
                var candidate = candidates[index];
                candidates.RemoveAt(index);
                var next = picked.Append(candidate).ToArray();
                if (isLegal(next)) picked.Add(candidate);
            }
            return picked.ToArray();
        }
    }
}
