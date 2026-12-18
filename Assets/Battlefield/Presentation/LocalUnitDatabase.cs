using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    /// <summary>Searchable snapshot of the private local catalog. Unit creation is opt-in by stable ID.</summary>
    public sealed class LocalUnitDatabase
    {
        public const int SchemaVersion = 1;
        public const string GenericInfantryId = "alphastrike:generic-rifle-infantry";

        [Serializable] private sealed class Snapshot
        {
            public int schemaVersion, cutoffYear;
            public Chassis[] chassis;
            public Variant[] variants;
            public ModelReference[] modelReferences;
        }

        [Serializable] private sealed class Chassis
        {
            public string id, name, unitClass, modelReferenceId;
        }

        [Serializable] private sealed class ModelReference
        {
            public string id, assetKey;
        }

        [Serializable] private sealed class Movement
        {
            public string mode;
            public int inches;
            public bool primary;
        }

        [Serializable] private sealed class Metadata
        {
            public string chassis, model, techBase;
            public int year;
        }

        [Serializable] private sealed class Card
        {
            public string TP;
            public int PV, SZ, TMM, OV, Arm, Str;
            public Damage dmg;
        }

        [Serializable] private sealed class Damage
        {
            public string dmgS, dmgM, dmgL;
        }

        [Serializable] private sealed class Variant
        {
            public string id, chassisId, unitClass, deploymentBlock;
            public Movement[] movement;
            public Metadata metadata;
            public Card card;
            public string[] simulationAbilities, unsupportedAbilities;
        }

        private readonly Dictionary<string, Variant> variants = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Chassis> chassis = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ModelReference> models = new(StringComparer.Ordinal);

        public IEnumerable<string> VariantIds => variants.Keys;
        public int CutoffYear { get; }

        private LocalUnitDatabase(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.schemaVersion != SchemaVersion || snapshot.cutoffYear != 3061 ||
                snapshot.variants == null || snapshot.chassis == null || snapshot.modelReferences == null)
                throw new InvalidDataException("Expected a Phase 3A MekBay schema v1 catalog through 3061.");

            CutoffYear = snapshot.cutoffYear;
            foreach (var model in snapshot.modelReferences)
            {
                if (string.IsNullOrWhiteSpace(model?.id) || !models.TryAdd(model.id, model))
                    throw new InvalidDataException("Missing or duplicate model reference ID.");
            }

            foreach (var entry in snapshot.chassis)
            {
                if (string.IsNullOrWhiteSpace(entry?.id) || string.IsNullOrWhiteSpace(entry.name) ||
                    entry.modelReferenceId == null || !models.ContainsKey(entry.modelReferenceId) || !chassis.TryAdd(entry.id, entry))
                    throw new InvalidDataException("Invalid or duplicate chassis reference.");
            }

            foreach (var variant in snapshot.variants)
            {
                if (string.IsNullOrWhiteSpace(variant?.id) || variant.id == GenericInfantryId ||
                    variant.chassisId == null || !chassis.TryGetValue(variant.chassisId, out var entry) ||
                    entry.unitClass != variant.unitClass || variant.metadata == null ||
                    variant.metadata.year <= 0 || variant.metadata.year > CutoffYear || !variants.TryAdd(variant.id, variant))
                    throw new InvalidDataException("Invalid or duplicate unit variant.");
            }
        }

        public static LocalUnitDatabase Load(string path) =>
            new(JsonUtility.FromJson<Snapshot>(File.ReadAllText(path)));

        public string ModelReferenceIdFor(string id) => chassis[variants[id].chassisId].modelReferenceId;
        public string ModelAssetKeyFor(string id) => models[ModelReferenceIdFor(id)].assetKey;
        public IReadOnlyList<string> UnsupportedAbilitiesFor(string id) =>
            Array.AsReadOnly(variants[id].unsupportedAbilities ?? Array.Empty<string>());

        public bool TryCreateDefinition(string id, int skill, out UnitDefinition definition, out string reason, string network = null)
        {
            definition = null;
            if (skill < 0 || skill > 7) throw new ArgumentOutOfRangeException(nameof(skill));
            if (id == GenericInfantryId)
            {
                var generic = PrototypeUnitData.Load("PrototypeInfantry");
                var template = generic.Profile;
                var profile = new UnitProfile(template.Variant, template.Kind, true, template.Pv, skill,
                    template.Size, template.Tmm, template.ShortDamage, template.MediumDamage, template.LongDamage,
                    template.Overheat, template.Armor, template.Structure, CopyAbilities(template.Sua), motive: template.Motive);
                definition = new UnitDefinition(id, generic.DisplayName, generic.GroundMove, profile);
                reason = null;
                return true;
            }

            if (id == null || !variants.TryGetValue(id, out var variant))
            {
                reason = "Unit ID is not in this catalog.";
                return false;
            }

            reason = variant.deploymentBlock;
            if (!string.IsNullOrEmpty(reason)) return false;

            var card = variant.card;
            if (card?.dmg == null || card.PV <= 0 || card.SZ <= 0 || card.Str <= 0 ||
                card.Arm < 0 || card.OV < 0 || card.TMM < 0 || string.IsNullOrWhiteSpace(variant.metadata.chassis) ||
                !Enum.TryParse(variant.unitClass, out UnitKind kind) ||
                !TryMovement(variant, kind, out GroundMotive motive, out int ground, out int jump, out int swim) ||
                variant.simulationAbilities == null)
            {
                reason = "Catalog data cannot be represented by the current ground simulation.";
                return false;
            }

            var abilities = Array.ConvertAll(variant.simulationAbilities, code =>
                new AbilityTag(code, code is { Length: > 0 } ? $"MekBay card. See the SUA reference for {code}." : "Invalid SUA."));
            if (swim > 0 && !Array.Exists(abilities, tag => tag.Code == "UMU"))
            {
                reason = "The card lacks UMU for its submerged movement.";
                return false;
            }
            var profileKind = kind == UnitKind.Vtol && card.TP == "SV" ? UnitKind.SupportVehicle : kind;
            var unit = new UnitProfile(variant.metadata.model, profileKind, false, card.PV, skill, card.SZ, card.TMM,
                card.dmg.dmgS, card.dmg.dmgM, card.dmg.dmgL, card.OV, card.Arm, card.Str, abilities, motive: motive);
            var displayName = string.IsNullOrEmpty(variant.metadata.model)
                ? variant.metadata.chassis : $"{variant.metadata.chassis} {variant.metadata.model}";
            definition = new UnitDefinition(id, displayName, ground, unit, jumpMove: jump, network: network, swimMove: swim);
            reason = null;
            return true;
        }

        private static AbilityTag[] CopyAbilities(IReadOnlyList<AbilityTag> source)
        {
            var tags = new AbilityTag[source.Count];
            for (int i = 0; i < tags.Length; i++) tags[i] = source[i];
            return tags;
        }

        private static bool TryMovement(Variant variant, UnitKind kind, out GroundMotive motive,
            out int ground, out int jump, out int swim)
        {
            motive = default;
            ground = jump = swim = 0;
            if (variant.movement == null) return false;
            var modes = new Dictionary<string, int>(StringComparer.Ordinal);
            string primary = null;
            foreach (var entry in variant.movement)
            {
                if (entry?.mode == null || entry.inches < 0 || !modes.TryAdd(entry.mode, entry.inches)) return false;
                if (!entry.primary) continue;
                if (primary != null) return false;
                primary = entry.mode;
            }

            if (primary == null) return false;
            jump = modes.GetValueOrDefault("j");
            swim = modes.GetValueOrDefault("s");
            if (kind is UnitKind.BattleMech or UnitKind.IndustrialMech ||
                kind == UnitKind.BattleArmor)
            {
                bool infantry = kind == UnitKind.BattleArmor;
                string walking = infantry ? "f" : "";
                foreach (var mode in modes.Keys)
                    if (mode != walking && mode != "j" && !(infantry && mode == "s")) return false;
                motive = infantry ? GroundMotive.Foot : GroundMotive.Mech;
                // A jump-only printed MV uses that allowance on land as well.
                ground = modes.GetValueOrDefault(walking, jump);
                return true;
            }

            if (modes.Count != 1 || (kind == UnitKind.Vtol) != (primary == "v")) return false;
            motive = primary switch
            {
                "t" => GroundMotive.Tracked,
                "w" => GroundMotive.Wheeled,
                "h" => GroundMotive.Hover,
                "v" => GroundMotive.Vtol,
                _ => GroundMotive.Mech
            };
            ground = modes[primary];
            return motive != GroundMotive.Mech;
        }
    }
}
