using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum StrategicEventKind { Alliance, Hostility, Neutrality, War, Peace, Partition, Union, Conference }

    public sealed class StrategicHistoricalEvent
    {
        public string Id, A, B, Label, War, Site, Source, AlternateA, AlternateB;
        public StrategicEventKind Kind;
        public int Date, AllegianceDate, FrontierDeploymentDate;
        public int? ReserveShare;
        public string[] Systems = Array.Empty<string>();
        public string[] AlternateOwners = Array.Empty<string>();
    }

    public sealed partial class StrategicSimulationState
    {
        public List<string> AppliedHistory = new();
        public StrategicHistoricalEvent[] Timeline = Array.Empty<StrategicHistoricalEvent>();
    }

    public sealed partial class StrategicSimulation
    {
        private Dictionary<string, StrategicSystem> historicalWorlds;
        private Dictionary<string, StrategicFaction> historicalFactions;

        public static void ValidateHistory(IEnumerable<StrategicHistoricalEvent> timeline)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in timeline)
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || !seen.Add(item.Id) || !StrategicDate.Valid(item.Date) ||
                    item.AllegianceDate != 0 && !StrategicDate.Valid(item.AllegianceDate) ||
                    item.FrontierDeploymentDate != 0 && !StrategicDate.Valid(item.FrontierDeploymentDate) ||
                    item.ReserveShare is < 0 or > 100 || !Enum.IsDefined(typeof(StrategicEventKind), item.Kind) ||
                    item.Systems == null || item.AlternateOwners == null || string.IsNullOrWhiteSpace(item.Label))
                    throw new ArgumentException("Invalid or duplicated historical event.");
        }

        public void BindHistory(StrategicCatalog catalog)
        {
            historicalWorlds = catalog.Systems.Where(system => !system.Connector).ToDictionary(system => system.Id, StringComparer.Ordinal);
            historicalFactions = catalog.Factions.ToDictionary(faction => faction.Id, StringComparer.Ordinal);
        }

        public void InitializeHistory(StrategicCatalog catalog, StrategicHistoricalEvent[] events)
        {
            if (State.Timeline.Length != 0 || State.AppliedHistory.Count != 0)
                throw new InvalidOperationException("Strategic history is already initialized.");
            ValidateHistory(events);
            BindHistory(catalog);
            State.Timeline = events.OrderBy(item => item.Date).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
            foreach (var item in State.Timeline.Where(item => item.Date / 100 <= State.Month))
            {
                bool current = item.Date / 100 == State.Month;
                bool ongoingWar = item.Kind == StrategicEventKind.War && !State.Timeline.Any(other =>
                    other.Kind == StrategicEventKind.Peace && other.War == item.War && other.Date / 100 <= State.Month);
                if (current || ongoingWar || item.Kind is StrategicEventKind.Alliance or StrategicEventKind.Hostility or StrategicEventKind.Neutrality)
                    ResolveEvent(item);
                else State.AppliedHistory.Add(item.Id);
            }
            CheckConservation();
        }

        partial void ApplyHistoricalEvents()
        {
            foreach (var item in State.Timeline)
                if (item.Date / 100 <= State.Month && !State.AppliedHistory.Contains(item.Id)) ResolveEvent(item);
        }

        private bool ActiveFaction(string id) => id != null && factions.TryGetValue(id, out var faction) &&
            State.Worlds.Any(world => world.Owner == id || faction.Reference > 0 && world.Claimants.Contains(id));

        private void ResolveEvent(StrategicHistoricalEvent item)
        {
            if (State.AppliedHistory.Contains(item.Id)) return;
            State.AppliedHistory.Add(item.Id);
            bool resolved = item.Kind switch
            {
                StrategicEventKind.Alliance => ActiveFaction(item.A) && ActiveFaction(item.B) && SetRelationship(item.A, item.B, StrategicRelations.Allied),
                StrategicEventKind.Hostility => ActiveFaction(item.A) && ActiveFaction(item.B) && SetRelationship(item.A, item.B, StrategicRelations.BorderDispute),
                StrategicEventKind.Neutrality => SetRelationship(item.A, item.B, StrategicRelations.Neutral),
                StrategicEventKind.War => OpenHistoricalWar(item),
                StrategicEventKind.Peace => EndWar(item.War),
                StrategicEventKind.Partition or StrategicEventKind.Union => TransferOwnership(item),
                StrategicEventKind.Conference => Conference(item),
                _ => false
            };
            if (resolved && item.Kind != StrategicEventKind.Conference)
                Publish("history", item.Site, item.Label, item.Source);
            else if (!resolved && item.Kind != StrategicEventKind.Peace)
                Publish("divergence", item.Site, $"{item.Label} · no eligible participants or locations", item.Source);
        }

        private bool OpenHistoricalWar(StrategicHistoricalEvent item)
        {
            string attacker = ActiveFaction(item.A) ? item.A : item.AlternateA;
            string defender = ActiveFaction(item.B) ? item.B : item.AlternateB;
            return ActiveFaction(attacker) && ActiveFaction(defender) &&
                DeclareWar(item.War, attacker, defender, WarFronts(item, attacker, defender), item.FrontierDeploymentDate / 100);
        }

        private string[] WarFronts(StrategicHistoricalEvent item, string attacker, string defender)
        {
            if (item.Systems.Length > 0 || item.AllegianceDate == 0 || historicalWorlds == null) return item.Systems;
            int start = item.Date;
            return historicalWorlds.Values.Where(system => system.Facts.Any(fact =>
                    fact.Key == "faction" && fact.Date >= start && fact.Date <= item.AllegianceDate &&
                    (fact.Values.Contains(item.A) || fact.Values.Contains(attacker))) &&
                worlds[system.Id].Owner == defender).Select(system => system.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        }

        private bool EarlyFrontierObjective(string faction, string id, int deployment)
        {
            if (historicalWorlds == null || !historicalWorlds.TryGetValue(id, out var source)) return false;
            int latest = CampaignCalendar.Add(deployment, 3);
            return source.Facts.Any(fact => fact.Key == "faction" && fact.Date / 100 >= deployment &&
                fact.Date / 100 <= latest && fact.Values.Contains(faction));
        }

        private bool Conference(StrategicHistoricalEvent item)
        {
            if (item.Site == null || historicalWorlds == null || !historicalWorlds.TryGetValue(item.Site, out var original)) return false;
            var selected = State.Worlds.Where(world => world.Inhabited && world.Owner != null &&
                    (world.Id == item.Site ? world.Owner == item.B : item.AlternateOwners.Contains(world.Owner)) &&
                    historicalWorlds.TryGetValue(world.Id, out var system) &&
                    StrategicHex.Squared(original.X, original.Y, system.X, system.Y) <= 90 * 90)
                .OrderBy(world => world.Id == item.Site ? -1 : StrategicHex.Squared(original.X, original.Y,
                    historicalWorlds[world.Id].X, historicalWorlds[world.Id].Y)).ThenBy(world => world.Id, StringComparer.Ordinal)
                .FirstOrDefault();
            if (selected == null) return false;
            Publish("history", selected.Id, item.Label, selected.Id == item.Site ? item.Source :
                $"Historical location unavailable. Alternate host: {selected.Id}. {item.Source}");
            return true;
        }

        private bool TransferOwnership(StrategicHistoricalEvent item)
        {
            if (!ValidPair(item.A, item.B) || !ActiveFaction(item.A)) return false;
            bool union = item.Kind == StrategicEventKind.Union;
            var explicitWorlds = new HashSet<string>(item.Systems, StringComparer.Ordinal);
            var elected = State.Worlds.Where(world => world.Owner == item.A &&
                (union || explicitWorlds.Contains(world.Id) || item.AllegianceDate != 0 && historicalWorlds != null &&
                    historicalWorlds.TryGetValue(world.Id, out var source) && source.Ownership(item.AllegianceDate).Owners.Contains(item.B)))
                .Select(world => world.Id).ToHashSet(StringComparer.Ordinal);
            if (elected.Count == 0) return false;
            var from = factions[item.A];
            var to = factions[item.B];
            int percentage = union ? 100 : item.ReserveShare ?? 40 + Roll(20);
            long moved = Percent(from.Reserve, percentage);
            from.Reserve -= moved;
            to.Reserve += moved;
            if (union)
            {
                to.OtherCommitments += from.OtherCommitments;
                from.OtherCommitments = 0;
                to.DisplacedMilitia += from.DisplacedMilitia;
                from.DisplacedMilitia = 0;
            }
            foreach (var id in elected)
            {
                var world = worlds[id];
                world.Owner = item.B;
                world.Claimants = new[] { item.B };
                if (world.Hub == StrategicHub.Primary && historicalFactions != null &&
                    historicalFactions.TryGetValue(item.B, out var sovereign) &&
                    !string.Equals(sovereign.ValueAt("capital", item.Date, sovereign.Capital), historicalWorlds[id].NameAt(item.Date),
                        StringComparison.OrdinalIgnoreCase))
                    world.Hub = StrategicHub.Regional;
            }
            State.TerritorialRevision++;
            State.PoliticalRevision++;
            foreach (var transfer in State.Transit)
            {
                bool transfersWithForce = transfer.Operation != null && State.Invasions.Any(operation =>
                    operation.Id == transfer.Operation && elected.Contains(operation.Origin));
                if (transfer.Owner == item.A && (transfer.Operation == null && elected.Contains(transfer.Destination) || transfersWithForce))
                {
                    transfer.Owner = item.B;
                    transfer.Pool = null;
                }
            }
            foreach (var operation in State.Invasions.ToArray())
            {
                if (operation.Attacker == item.A && elected.Contains(operation.Origin))
                {
                    operation.Attacker = item.B;
                    operation.War = null;
                    EndInvasion(operation, false, "Forces recalled on historical realignment");
                }
                else if (operation.Defender == item.A && elected.Contains(operation.Target))
                    EndInvasion(operation, false, "Defender changed allegiance");
            }
            if (union)
                foreach (var war in State.Wars.Where(war => war.Includes(item.A)).ToArray())
                {
                    long inherited = war.Balance(item.A);
                    war.Transfer(item.A, -inherited);
                    to.Reserve += inherited;
                    EndWar(war.Id);
                }
            RevalidateTransit();
            Publish("realignment", item.Site, $"{item.B} receives {elected.Count} systems and {moved} reserve PV",
                $"{percentage}% of {item.A} free reserves; garrisons remain with their systems.");
            return true;
        }
    }
}
