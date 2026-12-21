using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

namespace AlphaStrike.Battlefield
{
    public sealed partial class LocalUnitDatabase
    {
        internal bool WorkshopProfile(string id, out WorkshopEquipment equipment)
        {
            equipment = default;
            if (!TryCreateDefinition(id, 4, out var definition, out _, applyCutoff: false)) return false;
            variants.TryGetValue(id, out var record);
            var source = record?.metadata;
            equipment = new WorkshopEquipment(record?.chassisId, definition.DisplayName,
                source?.tons > 0 ? source.tons : null, source?.mixed == true || source?.techBase == "Clan",
                source?.omni > 0 && !definition.Profile.IsInfantry, definition);
            return true;
        }

        internal IEnumerable<string> WorkshopVariants(string chassis) => chassis == null ? Array.Empty<string>() :
            variants.Values.Where(row => row.chassisId == chassis).Select(row => row.id).OrderBy(id => id, StringComparer.Ordinal);
    }

    internal sealed class CampaignWorkshopCatalog : IWorkshopCatalog
    {
        private readonly LocalUnitDatabase units;
        private readonly StrategicAtlas atlas;
        private readonly CampaignPersonnel personnel;

        internal CampaignWorkshopCatalog(LocalUnitDatabase units, StrategicAtlas atlas, CampaignPersonnel personnel) =>
            (this.units, this.atlas, this.personnel) = (units, atlas, personnel);

        public bool TryEquipment(string variant, out WorkshopEquipment equipment) => units.WorkshopProfile(variant, out equipment);
        public IEnumerable<string> Variants(string chassis) => units.WorkshopVariants(chassis);

        public bool RefitEligible(CampaignState state, string variant, string contractFaction) =>
            units.GetHistoricalAvailability(variant, state.Month / 100,
                factionId: contractFaction ?? state.AllegianceFactionId) == HistoricalAvailability.ListedInEra;

        public bool Facility(CampaignState state, WorkshopEquipment equipment)
        {
            if (equipment.Chassis == null || !atlas.Systems.TryGetValue(state.LocationSystemId, out var world)) return false;
            return SupportsConventionalRefit(world, CampaignCalendar.FirstDay(state.Month));
        }

        internal static bool SupportsConventionalRefit(StrategicSystem world, int date)
        {
            if (world == null || world.Connector) return false;
            var fact = new StrategicPlanetaryProfile(world, date).Primary("repairFacility");
            if (fact != null && fact.Evidence is (StrategicEvidence.Source or StrategicEvidence.Override))
                return Enabled(fact.Value) || (fact.Values ?? Array.Empty<string>()).Any(Enabled);
            return Qualifies(world.Rating("technology", date)) && Qualifies(world.Rating("industry", date));
        }

        private static bool Qualifies(StrategicFact rating) => rating != null && rating.Evidence != StrategicEvidence.Procedural &&
            int.TryParse(rating.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value is >= 3 and <= 5;

        private static bool Enabled(string value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);

        public bool PilotCompatible(CampaignState state, CampaignUnit unit, string variant)
        {
            if (!unit.PilotId.HasValue) return true;
            var pilot = state.Pilots.FirstOrDefault(row => row.Id == unit.PilotId.Value);
            if (pilot.Id == Guid.Empty) return false;
            var identity = personnel.Record(state, CampaignPersonnel.Read(state), pilot);
            unit.VariantId = variant;
            return personnel.ValidateAbilities(unit, pilot.Skill, identity.Spa, pilot.Id == state.CommanderId) == null;
        }
    }
}
