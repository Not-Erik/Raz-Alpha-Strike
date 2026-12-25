using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignContractCatalog : ICampaignContractCatalog
    {
        private readonly LocalUnitDatabase units;
        private readonly StrategicAtlas atlas;
        private readonly StrategicJumpGraph graph;
        private readonly CampaignPersonnel personnel;
        private readonly CampaignEconomyCatalog economy;
        private readonly CampaignCreation locations;

        internal CampaignContractCatalog(LocalUnitDatabase units, StrategicAtlas atlas, StrategicJumpGraph graph, CampaignPersonnel personnel,
            CampaignCreation locations = null)
        {
            (this.units, this.atlas, this.graph, this.personnel) = (units, atlas, graph, personnel);
            economy = new CampaignEconomyCatalog(units, atlas);
            this.locations = locations ?? new CampaignCreation(units, atlas, new StrategicHistoryPolicy());
        }

        public bool CanTravel(CampaignState state, string system) => graph.Find(state.LocationSystemId, system,
            node => Navigable(node, CampaignCalendar.FirstDay(state.Month))) != null;

        private static bool Navigable(StrategicSystem system, int date) => system.Connector ||
            system.Ownership(date).State != StrategicOwnership.Undiscovered;

        public IEnumerable<ContractSite> Sites(CampaignState state) =>
            Sites(units, atlas, graph, state.Month, state.LocationSystemId);

        internal static IEnumerable<ContractSite> Sites(LocalUnitDatabase units, StrategicAtlas atlas,
            StrategicJumpGraph graph, int month, string origin)
        {
            int date = CampaignCalendar.FirstDay(month);
            var seen = new HashSet<string>(StringComparer.Ordinal) { origin };
            var queue = new Queue<(string Id, int Jump)>();
            queue.Enqueue((origin, 0));
            while (queue.TryDequeue(out var item))
            {
                if (!atlas.Systems.TryGetValue(item.Id, out var node)) continue;
                if (!node.Connector && node.Ownership(date) is var location && location.State == StrategicOwnership.Owned)
                {
                    string faction = NativeFaction(units, atlas, month, location.Owners[0]);
                    if (faction != null) yield return new ContractSite(item.Id, faction, item.Jump);
                }
                if (item.Jump == 4) continue;
                foreach (var (next, _) in graph.Connections(item.Id))
                    if (Navigable(next, date) && seen.Add(next.Id)) queue.Enqueue((next.Id, item.Jump + 1));
            }
        }

        private static string NativeFaction(LocalUnitDatabase units, StrategicAtlas atlas, int month, string owner)
        {
            if (owner == null || !atlas.Factions.TryGetValue(owner, out var faction)) return null;
            var eligible = faction.MulIds.Append(faction.ExistingId).Where(key => key != null &&
                units.FactionSetupBlock(month / 100, key) == null).Distinct(StringComparer.Ordinal).ToArray();
            return eligible.Length == 1 ? eligible[0] : null;
        }

        internal (string Invasion, string System, string Employer, string Enemy, bool Attack)[] Fronts(CampaignState state, ContractSite[] sites)
        {
            var military = CampaignStrategic.Read(state);
            if (military == null) return Array.Empty<(string, string, string, string, bool)>();
            var regionalSystems = sites.Select(site => site.Id).ToHashSet(StringComparer.Ordinal);
            var results = new List<(string, string, string, string, bool)>();
            foreach (var operation in military.Invasions.OrderBy(op => op.Id, StringComparer.Ordinal))
            {
                if (!regionalSystems.Contains(operation.Target)) continue;
                string attacker = NativeFaction(units, atlas, state.Month, operation.Attacker);
                string defender = NativeFaction(units, atlas, state.Month, operation.Defender);
                if (attacker == null || defender == null || attacker == defender) continue;
                if ((state.Career != CampaignCareer.Mercenary || !CampaignCreation.PublicHiringSuspended(attacker, state.Month)) &&
                    CampaignPricing.Standing(state, attacker) > CampaignPricing.ClosedStanding && !CampaignMilitary.Banned(state, attacker))
                    results.Add((operation.Id, operation.Target, attacker, defender, true));
                if ((state.Career != CampaignCareer.Mercenary || !CampaignCreation.PublicHiringSuspended(defender, state.Month)) &&
                    CampaignPricing.Standing(state, defender) > CampaignPricing.ClosedStanding && !CampaignMilitary.Banned(state, defender))
                    results.Add((operation.Id, operation.Target, defender, attacker, false));
            }
            return results.ToArray();
        }

        // MekHQ records size bands separately from letter grades. They determine offer volume only.
        internal int UngradedOfferCount(CampaignState state)
        {
            if (!atlas.Systems.TryGetValue(state.LocationSystemId, out var node) || node.Connector) return 1;
            var hall = new StrategicPlanetaryProfile(node, CampaignCalendar.FirstDay(state.Month)).Primary("hiringHall");
            if (hall?.Evidence is not (StrategicEvidence.Source or StrategicEvidence.Override)) return 1;
            return hall.Value?.ToUpperInvariant() switch { "GREAT" => 3, "STANDARD" => 2, _ => 1 };
        }

        public int HiringHall(CampaignState state)
        {
            if (!atlas.Systems.TryGetValue(state.LocationSystemId, out var node) || node.Connector) return 0;
            int date = CampaignCalendar.FirstDay(state.Month);
            var explicitHall = new StrategicPlanetaryProfile(node, date).Primary("hiringHall");
            if (units != null && locations.AdaptedHalls(state.Month).Contains(node.Id)) return 3;
            if (explicitHall?.Value?.Length == 1 && explicitHall.Evidence is StrategicEvidence.Source or StrategicEvidence.Override &&
                char.ToUpperInvariant(explicitHall.Value[0]) is >= 'A' and <= 'F')
                return char.ToUpperInvariant(explicitHall.Value[0]) - 'A' + 1;
            // The published locations are evidenced for the Reach era. Earlier operation is not inferred.
            if (state.Month / 100 < 3152 || explicitHall?.Value == "NONE") return 0;
            return node.Name is "Tybalt" or "Proserpina" ? 3 : 0;
        }

        public int HallTypeShift(CampaignState state) => state.Month < 315201 || HiringHall(state) == 0 ? 0 :
            atlas.Systems[state.LocationSystemId].Name switch { "Tybalt" => -1, "Proserpina" => 1, _ => 0 };

        public bool TryUnit(CampaignState state, CampaignUnit unit, bool track, out UnitDefinition definition)
        {
            definition = null;
            if (unit.VariantId == null ||
                units.GetHistoricalAvailability(unit.VariantId, state.Month / 100) != HistoricalAvailability.ListedInEra) return false;
            if (track)
                return personnel.PrepareTrackPilot(state, unit.Id, out definition, out _) == null &&
                    (!unit.PilotId.HasValue || CampaignPersonnel.Read(state).Find(unit.PilotId.Value)?.Wounds is not >= 3);
            int skill = state.Pilots.FirstOrDefault(pilot => pilot.Id == unit.PilotId).Skill;
            return units.TryCreateDefinition(unit.VariantId, unit.PilotId.HasValue ? skill : 4, out definition, out _, applyCutoff: false);
        }

        public CampaignHireOffer Quote(CampaignState state, CampaignContract contract, ContractTrack track, int size, int skill, long fee, int pick)
        {
            int year = state.Month / 100;
            string faction = LocalUnitDatabase.MercenaryFactionKey;
            var pool = units.VariantIds.Where(id => units.GetHistoricalAvailability(id, year, factionId: faction) ==
                HistoricalAvailability.ListedInEra && units.TryCreateDefinition(id, skill, out var profile, out _, applyCutoff: false) &&
                profile.Profile.Kind == UnitKind.BattleMech && profile.Profile.Size == size &&
                CombatPointValue.Adjust(profile.Profile.Pv, skill) < track.Scale * 100).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            if (pool.Length == 0) return null;
            var pilotId = CampaignEconomy.LotId(state.Id, state.Month, track.Id + "/hire-pilot");
            var pilot = economy.Recruit(state, new CampaignStock { Id = pilotId, Skill = skill }, faction);
            return new CampaignHireOffer
            {
                ContractId = contract.Offer.Id, Pilot = pilot, TrackHirePrice = fee,
                Unit = new CampaignUnit { Id = CampaignEconomy.LotId(state.Id, state.Month, track.Id + "/hire-unit"),
                    PilotId = pilotId, VariantId = pool[(pick - 1) % pool.Length] }
            };
        }
    }
}
