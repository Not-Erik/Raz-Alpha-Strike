using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal static class PilotRandomizer
    {
        private static readonly string[] Given = { "Ari", "Dara", "Inez", "Kai", "Lin", "Mara", "Noor", "Ren", "Sora", "Tariq" };
        private static readonly string[] Surnames = { "Arden", "Batra", "Chen", "Duarte", "Okafor", "Park", "Reyes", "Sato", "Vale" };
        private static readonly string[] Callsigns = { "Anchor", "Beacon", "Bramble", "Cipher", "Flint", "Kite", "Mica", "Rook", "Talon", "Wren" };

        internal static Random CreateRandom() => new(Guid.NewGuid().GetHashCode());
        internal static string Name(Random random) => $"{Given[random.Next(Given.Length)]} {Surnames[random.Next(Surnames.Length)]}";
        internal static string Callsign(Random random) => Callsigns[random.Next(Callsigns.Length)];
        internal static PortraitLayerChoice[] Portrait(Random random) => PortraitCatalog.Shared.Normalize(null, random);

        internal static BattlePilot NewPilot()
        {
            var random = CreateRandom();
            return new BattlePilot(Guid.NewGuid(), Name(random), Callsign(random), 4, portrait: Portrait(random));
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
