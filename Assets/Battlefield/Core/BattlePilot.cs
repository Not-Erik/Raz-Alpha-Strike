using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public readonly struct PortraitLayerChoice
    {
        public string LayerId { get; }
        public string VariantId { get; }
        public string ColorId { get; }

        public PortraitLayerChoice(string layerId, string variantId, string colorId) =>
            (LayerId, VariantId, ColorId) = (layerId, variantId, colorId);
    }

    /// <summary>One crew assignment, independent of the printed unit profile.</summary>
    public sealed class BattlePilot
    {
        public Guid Id { get; }
        public string Name { get; }
        public string Callsign { get; }
        public string OriginFaction { get; }
        public string FactionBorn => OriginFaction;
        public string CultureId { get; }
        public int Skill { get; }
        public IReadOnlyList<AbilityTag> Abilities { get; }
        public IReadOnlyList<PortraitLayerChoice> Portrait { get; }
        public string DisplayName => string.IsNullOrEmpty(Callsign) ? Name :
            string.IsNullOrEmpty(Name) ? Callsign : $"{Name} · {Callsign}";

        public BattlePilot(Guid id, string name, string callsign, int skill,
            IEnumerable<AbilityTag> abilities = null, IEnumerable<PortraitLayerChoice> portrait = null,
            string originFaction = null, string cultureId = null)
        {
            if (id == Guid.Empty) throw new ArgumentException("Pilot ID must be present.", nameof(id));
            if (skill is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(skill));
            Id = id;
            Name = CheckedText(name, 44, nameof(name));
            Callsign = CheckedText(callsign, 24, nameof(callsign));
            OriginFaction = CheckedText(originFaction, 80, nameof(originFaction));
            CultureId = CheckedText(cultureId, 80, nameof(cultureId));
            Skill = skill;
            var training = abilities == null ? new List<AbilityTag>() : new List<AbilityTag>(abilities);
            if (training.Exists(tag => string.IsNullOrWhiteSpace(tag?.Code)))
                throw new ArgumentException("Pilot ability codes are required.", nameof(abilities));
            Abilities = training.AsReadOnly();
            Portrait = (portrait == null ? new List<PortraitLayerChoice>() : new List<PortraitLayerChoice>(portrait)).AsReadOnly();
        }

        private static string CheckedText(string value, int limit, string field)
        {
            value = value?.Trim() ?? "";
            if (value.Length > limit || Array.Exists(value.ToCharArray(), char.IsControl))
                throw new ArgumentException($"Enter at most {limit} characters on one line.", field);
            return value;
        }
    }
}
