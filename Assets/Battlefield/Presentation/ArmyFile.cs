using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal sealed class ArmyFile
    {
        internal const int CurrentVersion = 1;

        [JsonProperty(Required = Required.Always)] public int Version = CurrentVersion;
        [JsonProperty(Required = Required.Always)] public Guid ArmyId;
        [JsonProperty(Required = Required.Always)] public string Name;
        [JsonProperty(Required = Required.Always)] public ArmyRestrictions Restrictions;
        [JsonProperty(Required = Required.Always)] public ArmyOrganization Organization;
        [JsonProperty(Required = Required.Always)] public CommandAbility[] CommandAbilities;
        [JsonProperty(Required = Required.Always)] public int BspBudget;
        [JsonProperty(Required = Required.Always)] public ArmySupportOrder[] Support;
        [JsonProperty(Required = Required.Always)] public ArmyFileUnit[] Units;

        internal static string CheckedName(string name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 60 || name.Any(char.IsControl))
                throw new InvalidDataException("Enter an army name of 1–60 characters on one line.");
            return name;
        }

        internal static string CheckedSaveName(string name)
        {
            name = CheckedName(name);
            if (name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0 || name.EndsWith(".", StringComparison.Ordinal))
                throw new InvalidDataException("Use a name without filename punctuation or a trailing period.");
            string device = name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (device is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) ||
                    device.StartsWith("LPT", StringComparison.Ordinal)) && "123456789¹²³".Contains(device[3]))
                throw new InvalidDataException("Choose a name that is not reserved by Windows.");
            return name;
        }

        internal void Validate()
        {
            if (ArmyId == Guid.Empty || Version != CurrentVersion || Name != CheckedName(Name) ||
                Restrictions == null || Restrictions.Year < 1 || Restrictions.PvBudget < 0 ||
                BspBudget < 0 || CommandAbilities == null || Support == null || Units == null ||
                CommandAbilities.Distinct().Count() != CommandAbilities.Length ||
                !Enum.IsDefined(typeof(ArmyOrganization), Organization) ||
                CommandAbilities.Any(command => !Enum.IsDefined(typeof(CommandAbility), command)))
                throw new InvalidDataException("Army metadata, restrictions or command selections are invalid.");

            var supportTypes = new HashSet<BattlefieldSupport>();
            foreach (var order in Support)
                if (order == null || order.Quantity <= 0 || (uint)order.Type >= SupportRules.Count || !supportTypes.Add(order.Type))
                    throw new InvalidDataException("A support reservation is invalid or repeated.");

            var units = new HashSet<Guid>();
            var pilots = new HashSet<Guid>();
            foreach (var unit in Units)
            {
                if (unit == null || unit.Id == Guid.Empty || !units.Add(unit.Id) || string.IsNullOrWhiteSpace(unit.VariantId) ||
                    string.IsNullOrWhiteSpace(unit.Label) || unit.Pilot == null ||
                    !pilots.Add(unit.Pilot.Id) || !Enum.IsDefined(typeof(ArmyOfficer), unit.Officer) ||
                    !Enum.IsDefined(typeof(SpecialMunitions), unit.WeaponAmmo) || !Enum.IsDefined(typeof(ArtilleryAmmo), unit.ArtilleryAmmo))
                    throw new InvalidDataException("An army unit, its loadout or its assigned ID is invalid or repeated.");
                unit.Pilot.Validate();
            }
        }

        internal void Fork(string name)
        {
            Name = CheckedName(name);
            ArmyId = Guid.NewGuid();
            foreach (var unit in Units)
            {
                unit.Id = Guid.NewGuid();
                unit.Pilot.Id = Guid.NewGuid();
            }
        }
    }

    internal sealed class ArmyRestrictions
    {
        [JsonProperty(Required = Required.Always)] public bool Historical;
        [JsonProperty(Required = Required.Always)] public int Year;
        public string FactionId;
        public int? PvBudget;
        public bool AllowSandboxPvOverage;
    }

    internal sealed class ArmySupportOrder
    {
        [JsonProperty(Required = Required.Always)] public BattlefieldSupport Type;
        [JsonProperty(Required = Required.Always)] public int Quantity;
    }

    internal sealed class ArmyFileUnit
    {
        [JsonProperty(Required = Required.Always)] public Guid Id;
        [JsonProperty(Required = Required.Always)] public string VariantId;
        [JsonProperty(Required = Required.Always)] public string Label;
        [JsonProperty(Required = Required.Always)] public ArmyOfficer Officer;
        [JsonProperty(Required = Required.Always)] public SpecialMunitions WeaponAmmo;
        [JsonProperty(Required = Required.Always)] public ArtilleryAmmo ArtilleryAmmo;
        [JsonProperty(Required = Required.Always)] public ArmyFilePilot Pilot;
    }

    internal sealed class ArmyFilePilot
    {
        [JsonProperty(Required = Required.Always)] public Guid Id;
        [JsonProperty(Required = Required.Always)] public string Name;
        [JsonProperty(Required = Required.Always)] public string Callsign;
        [JsonProperty(Required = Required.Always)] public int Skill;
        [JsonProperty(Required = Required.Always)] public string[] Spa;
        [JsonProperty(Required = Required.Always)] public ArmyPortraitPart[] Portrait;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string OriginFaction;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string CultureId;

        internal void Validate()
        {
            if (Id == Guid.Empty || Name == null || Name.Length > 44 || Name.Any(char.IsControl) ||
                Callsign == null || Callsign.Length > 24 || Callsign.Any(char.IsControl) ||
                OriginFaction?.Length > 80 || OriginFaction?.Any(char.IsControl) == true ||
                CultureId?.Length > 80 || CultureId?.Any(char.IsControl) == true ||
                Skill is < 0 or > 7 || Spa == null || Spa.Any(string.IsNullOrWhiteSpace) || Portrait == null)
                throw new InvalidDataException("A pilot identity, Skill or SPA record is invalid.");
            var layers = new HashSet<string>(StringComparer.Ordinal);
            if (Portrait.Any(part => part == null || string.IsNullOrWhiteSpace(part.LayerId) ||
                string.IsNullOrWhiteSpace(part.VariantId) || !layers.Add(part.LayerId)))
                throw new InvalidDataException("A pilot portrait layer is missing or repeated.");
        }

        internal BattlePilot ToPilot() => new(Id, Name, Callsign, Skill, Spa.Select(code =>
            PilotRules.TrainingCost(code) > 0 ? PilotRules.Tag(code) : new AbilityTag(code, "Unsupported saved SPA.")),
                Portrait.Select(part => new PortraitLayerChoice(part.LayerId, part.VariantId, part.ColorId)), OriginFaction, CultureId);

        internal static ArmyFilePilot From(BattlePilot pilot) => new()
        {
            Id = pilot.Id, Name = pilot.Name, Callsign = pilot.Callsign, Skill = pilot.Skill,
            Spa = pilot.Abilities.Select(tag => tag.Code).ToArray(),
            OriginFaction = string.IsNullOrEmpty(pilot.OriginFaction) ? null : pilot.OriginFaction,
            CultureId = string.IsNullOrEmpty(pilot.CultureId) ? null : pilot.CultureId,
            Portrait = pilot.Portrait.Select(part => new ArmyPortraitPart
            {
                LayerId = part.LayerId, VariantId = part.VariantId, ColorId = part.ColorId
            }).ToArray()
        };
    }

    internal sealed class ArmyPortraitPart
    {
        [JsonProperty(Required = Required.Always)] public string LayerId;
        [JsonProperty(Required = Required.Always)] public string VariantId;
        public string ColorId;
    }

    internal sealed partial class ArmyDraft
    {
        internal ArmyFile ToFile(Guid id, string name) => new()
        {
            ArmyId = id, Name = ArmyFile.CheckedName(name), Organization = Organization, BspBudget = SupportBudget,
            Restrictions = new ArmyRestrictions
            {
                Historical = Historical, Year = Year, FactionId = FactionId, PvBudget = Budget,
                AllowSandboxPvOverage = AllowSandboxPvOverage
            },
            CommandAbilities = commands.OrderBy(command => command).ToArray(),
            Support = Enumerable.Range(0, support.Length).Where(index => support[index] > 0)
                .Select(index => new ArmySupportOrder { Type = (BattlefieldSupport)index, Quantity = support[index] }).ToArray(),
            Units = slots.Select(slot => new ArmyFileUnit
            {
                Id = slot.Id, VariantId = slot.VariantId, Label = slot.DisplayName, Officer = slot.Officer,
                Pilot = ArmyFilePilot.From(slot.Pilot), WeaponAmmo = slot.Munitions, ArtilleryAmmo = slot.Artillery
            }).ToArray()
        };

        internal static ArmyDraft FromFile(LocalUnitDatabase catalog, ArmyFile file)
        {
            file.Validate();
            var draft = new ArmyDraft(catalog)
            {
                Historical = file.Restrictions.Historical, Year = file.Restrictions.Year, FactionId = file.Restrictions.FactionId,
                Budget = file.Restrictions.PvBudget, AllowSandboxPvOverage = file.Restrictions.AllowSandboxPvOverage,
                Organization = file.Organization, SupportBudget = file.BspBudget
            };
            draft.commands.UnionWith(file.CommandAbilities);
            foreach (var order in file.Support) draft.support[(int)order.Type] = order.Quantity;
            foreach (var row in file.Units)
            {
                var pilot = PortraitCatalog.Shared.MigrateSavedPilot(row.Pilot.ToPilot());
                var slot = new ArmySlot(row.Id, row.VariantId, row.Label, pilot) { Officer = row.Officer };
                string blocked = draft.Project(row.VariantId, pilot.Skill, pilot.Abilities.ToArray(),
                    row.WeaponAmmo, row.ArtilleryAmmo, out var definition);
                slot.Update(definition, row.WeaponAmmo, row.ArtilleryAmmo, blocked);
                draft.slots.Add(slot);
            }
            return draft;
        }
    }
}
