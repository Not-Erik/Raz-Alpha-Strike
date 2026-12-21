using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    /// <summary>Searchable snapshot of the private local catalog. Unit creation is opt-in by stable ID.</summary>
    public sealed partial class LocalUnitDatabase
    {
        public const int SchemaVersion = 3;
        public const string GenericInfantryId = "alphastrike:generic-rifle-infantry";

        private sealed class Snapshot
        {
            public int schemaVersion;
            public Chassis[] chassis;
            public Variant[] variants;
            public ModelReference[] modelReferences;
            public CatalogAvailability[] availability;
            public NativeFactions nativeAvailability;
            public FactionHistory[] historyFactions;
        }

        private sealed class Chassis
        {
            public string id, name, unitClass, modelReferenceId;
        }

        private sealed class ModelReference
        {
            public string id, assetKey;
        }

        private sealed class Movement
        {
            public string mode;
            public int inches;
            public bool primary;
        }

        private sealed class Metadata
        {
            public string chassis, model, techBase, role, level;
            public bool mixed;
            public int omni;
            public decimal? tons;
        }

        private sealed class Card
        {
            public string TP, MV, MVp;
            public int? PV, SZ, TMM, OV, Arm, Str, Th;
            public bool usesOV, usesTh, usesE, usesArcs;
            public string[] specials;
            public Damage dmg;
            public AttackArc frontArc, leftArc, rightArc, rearArc;
        }

        private sealed class AttackArc
        {
            public Damage STD, CAP, SCAP, MSL;
            public string[] specials;
        }

        private sealed class Damage
        {
            public string dmgS, dmgM, dmgL, dmgE;
        }

        private sealed class Variant
        {
            public string id, chassisId, unitClass, implementationBlock;
            public int? introductionYear;
            public int Year => introductionYear.GetValueOrDefault();
            public Movement[] movement;
            public Metadata metadata;
            public Card card;
            public string[] simulationAbilities, unsupportedAbilities;
            [NonSerialized] public string supportReason;
        }

        private Dictionary<string, Variant> variants = new(StringComparer.Ordinal);
        private Dictionary<string, Chassis> chassis = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ModelReference> models = new(StringComparer.Ordinal);

        public IEnumerable<string> VariantIds => variants.Keys;
        public UnitUnlockPolicy Policy { get; }

        private LocalUnitDatabase(Snapshot snapshot, UnitUnlockPolicy policy)
        {
            if (snapshot == null || snapshot.schemaVersion != SchemaVersion ||
                snapshot.variants == null || snapshot.chassis == null || snapshot.modelReferences == null)
                throw new InvalidDataException("Expected a Phase 3B MekBay schema v3 catalog. Reimport the original MekBay ZIP.");

            Policy = policy;
            calendar = LoadCalendar();
            foreach (var model in snapshot.modelReferences)
            {
                if (string.IsNullOrWhiteSpace(model?.id) || !models.TryAdd(model.id, model))
                    throw new InvalidDataException("Missing or duplicate model reference ID.");
            }

            foreach (var entry in snapshot.chassis)
            {
                if (string.IsNullOrWhiteSpace(entry?.id) ||
                    entry.modelReferenceId == null || !models.ContainsKey(entry.modelReferenceId) || !chassis.TryAdd(entry.id, entry))
                    throw new InvalidDataException("Invalid or duplicate chassis reference.");
            }

            foreach (var variant in snapshot.variants)
            {
                if (string.IsNullOrWhiteSpace(variant?.id) || variant.id == GenericInfantryId ||
                    variant.chassisId == null || !chassis.TryGetValue(variant.chassisId, out var entry) ||
                    entry.unitClass != variant.unitClass || variant.metadata == null ||
                    !variants.TryAdd(variant.id, variant))
                    throw new InvalidDataException("Invalid or duplicate unit variant.");
                variant.supportReason = string.IsNullOrEmpty(variant.implementationBlock)
                    ? ValidateSimulationProfile(variant) : variant.implementationBlock;
            }
            IndexHistory(snapshot);
        }

        public static LocalUnitDatabase Load(string path, UnitUnlockPolicy policy = null)
        {
            try
            {
                using var file = File.OpenText(path);
                using var reader = new JsonTextReader(file) { DateParseHandling = DateParseHandling.None };
                return new LocalUnitDatabase(JsonSerializer.CreateDefault().Deserialize<Snapshot>(reader),
                    policy ?? UnitUnlockPolicy.LoadDefault());
            }
            catch (JsonException error)
            {
                throw new InvalidDataException("Invalid MekBay catalog JSON.", error);
            }
        }

        public string ModelReferenceIdFor(string id) => chassis[variants[id].chassisId].modelReferenceId;
        public string ModelAssetKeyFor(string id) => id != null && variants.TryGetValue(id, out var variant) &&
            chassis.TryGetValue(variant.chassisId, out var chassisEntry) &&
            models.TryGetValue(chassisEntry.modelReferenceId, out var model) ? model.assetKey : null;
        public IReadOnlyList<string> UnsupportedAbilitiesFor(string id) =>
            Array.AsReadOnly(variants[id].unsupportedAbilities ?? Array.Empty<string>());

        public UnitCatalogEligibility GetEligibility(string id, bool applyCutoff = true)
        {
            if (id == GenericInfantryId)
                return new(null, null, Policy.AllowsGenericInfantry ? null : "Generic infantry disabled by policy.");
            if (id == null || !variants.TryGetValue(id, out var variant))
                return new("Unit ID is not in this catalog.", null, null);

            string support = variant.supportReason;
            if (disabled.Contains((DatabaseOverrides.Kind.Units, id)) || disabled.Contains((DatabaseOverrides.Kind.Chassis, variant.chassisId)))
                support ??= "Disabled in Database Editor.";
            string era = !applyCutoff ? null : variant.Year <= 0 ? "Missing or invalid introduction year" :
                variant.Year > Policy.LatestIntroductionYear ? "Past configured introduction year" : null;
            string scope = Policy.AllowsClass(variant.unitClass) ? null : "Unit class disabled by policy";
            return new(support, era, scope);
        }

        private static bool TryGetSupportedKind(Variant variant, out UnitKind kind)
        {
            kind = variant.unitClass switch
            {
                "BattleMech" when variant.card?.TP == "BM" => UnitKind.BattleMech,
                "IndustrialMech" when variant.card?.TP == "IM" => UnitKind.IndustrialMech,
                "BattleArmor" when variant.card?.TP == "BA" => UnitKind.BattleArmor,
                "CombatVehicle" when variant.card?.TP == "CV" => UnitKind.CombatVehicle,
                "SupportVehicle" when variant.card?.TP == "SV" => UnitKind.SupportVehicle,
                "Vtol" when variant.card?.TP is "CV" or "SV" => UnitKind.Vtol,
                _ => UnitKind.ConventionalInfantry
            };
            return kind != UnitKind.ConventionalInfantry;
        }

        private static string ValidateSimulationProfile(Variant variant)
        {
            if (!TryGetSupportedKind(variant, out var kind)) return "Unsupported unit type";
            if (variant.unsupportedAbilities is { Length: > 0 }) return "Unverified or partially supported SUA";
            var card = variant.card;
            if (card?.dmg == null || !(card.PV > 0) || !(card.SZ > 0) || !(card.Str > 0) ||
                !(card.Arm >= 0) || !(card.OV >= 0) || !(card.TMM >= 0) || string.IsNullOrWhiteSpace(variant.metadata.chassis) ||
                !ValidDamage(card.dmg.dmgS) || !ValidDamage(card.dmg.dmgM) || !ValidDamage(card.dmg.dmgL) ||
                variant.simulationAbilities == null || Array.Exists(variant.simulationAbilities, string.IsNullOrWhiteSpace) ||
                !TryMovement(variant, kind, out _, out _, out _, out int swim))
                return "Catalog data cannot be represented by the current ground simulation.";
            return swim > 0 && Array.IndexOf(variant.simulationAbilities, "UMU") < 0
                ? "The card lacks UMU for its submerged movement." : null;
        }

        private static bool ValidDamage(string value) =>
            value == "0*" || int.TryParse(value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out _);

        public bool TryCreateDefinition(string id, int skill, out UnitDefinition definition, out string reason,
            string network = null, bool applyCutoff = true, AbilityTag[] spa = null,
            SpecialMunitions munitions = SpecialMunitions.None, ArtilleryAmmo artillery = ArtilleryAmmo.Standard)
        {
            definition = null;
            if (skill < 0 || skill > 7) throw new ArgumentOutOfRangeException(nameof(skill));
            reason = GetEligibility(id, applyCutoff).Block;
            if (reason != null) return false;
            if (id == GenericInfantryId)
            {
                var generic = PrototypeUnitData.Load("PrototypeInfantry");
                var template = generic.Profile;
                var profile = new UnitProfile(template.Variant, template.Kind, true, template.Pv, skill,
                    template.Size, template.Tmm, template.ShortDamage, template.MediumDamage, template.LongDamage,
                    template.Overheat, template.Armor, template.Structure, CopyAbilities(template.Sua), spa, template.Motive);
                definition = new UnitDefinition(id, generic.DisplayName, generic.GroundMove, profile);
                reason = null;
                return true;
            }

            var variant = variants[id];
            var card = variant.card;
            TryGetSupportedKind(variant, out var kind);
            TryMovement(variant, kind, out var motive, out var ground, out var jump, out var swim);
            var abilities = Array.ConvertAll(variant.simulationAbilities, code =>
                new AbilityTag(code, $"MekBay card. See the SUA reference for {code}."));
            var profileKind = kind == UnitKind.Vtol && card.TP == "SV" ? UnitKind.SupportVehicle : kind;
            var unit = new UnitProfile(variant.metadata.model, profileKind, false, card.PV.Value, skill, card.SZ.Value, card.TMM.Value,
                card.dmg.dmgS, card.dmg.dmgM, card.dmg.dmgL, card.OV.Value, card.Arm.Value, card.Str.Value, abilities, spa, motive);
            var displayName = string.IsNullOrEmpty(variant.metadata.model)
                ? variant.metadata.chassis : $"{variant.metadata.chassis} {variant.metadata.model}";
            definition = new UnitDefinition(id, displayName, ground, unit, jumpMove: jump, network: network, swimMove: swim,
                munitions: munitions, artilleryAmmunition: artillery);
            string visual = DatabaseOverrides.AssignedModel(id, variant.chassisId);
            if (DatabaseOverrides.Current?.Data.VariantPaint.ContainsKey(id) == true)
            {
                string resolved = MechGameplayVisuals.AssetIdFor(id, displayName, card.SZ.Value, visual, profileKind == UnitKind.BattleMech);
                string paint = DatabaseOverrides.PaintFor(id, resolved);
                if (paint != null) definition = definition.WithVisual(visual, paint);
            }
            if (visual != null && definition.VisualAsset == null) definition = definition.WithVisual(visual, null);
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
