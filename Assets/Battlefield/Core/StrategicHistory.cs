using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum StrategicEventKind { Alliance, Hostility, Neutrality, War, Peace, Partition, Union, Conference, Record, Deployment }

    public sealed class StrategicHistoricalEvent
    {
        public string Id, A, B, Label, War, Site, Source, AlternateA, AlternateB;
        public StrategicEventKind Kind;
        public int Date, AllegianceDate, FrontierDeploymentDate;
        public int DeploymentRegiments;
        public int? ReserveShare;
        public string[] Systems = Array.Empty<string>();
        public string[] AlternateOwners = Array.Empty<string>();
    }

    public sealed partial class StrategicSimulationState
    {
        public List<string> AppliedHistory = new();
        public StrategicHistoricalEvent[] Timeline = Array.Empty<StrategicHistoricalEvent>();
        public int HistoricalRevision;
    }

    public sealed partial class StrategicSimulation
    {
        private const int HistoryRevision = 1;
        private Dictionary<string, StrategicSystem> historicalWorlds;
        private StrategicCatalog hubCatalog;

        public static void ValidateHistory(IEnumerable<StrategicHistoricalEvent> timeline)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in timeline)
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || !seen.Add(item.Id) || !StrategicDate.Valid(item.Date) ||
                    item.AllegianceDate != 0 && !StrategicDate.Valid(item.AllegianceDate) ||
                    item.FrontierDeploymentDate != 0 && !StrategicDate.Valid(item.FrontierDeploymentDate) ||
                    item.ReserveShare is < 0 or > 100 || !Enum.IsDefined(typeof(StrategicEventKind), item.Kind) ||
                    item.Systems == null || item.AlternateOwners == null || string.IsNullOrWhiteSpace(item.Label) ||
                    item.Kind == StrategicEventKind.Deployment &&
                    (item.DeploymentRegiments is < 1 or > 100 || string.IsNullOrEmpty(item.A) ||
                        string.IsNullOrEmpty(item.B) || string.IsNullOrEmpty(item.Site) || string.IsNullOrEmpty(item.War)))
                    throw new ArgumentException("Invalid or duplicated historical event.");
        }

        public void BindHistory(StrategicCatalog catalog)
        {
            historicalWorlds = catalog.Systems.Where(system => !system.Connector).ToDictionary(system => system.Id, StringComparer.Ordinal);
            hubCatalog = catalog;
            if (State.HubRevision >= StrategicSimulationState.CurrentHubRevision) return;
            RefreshHubs(CampaignCalendar.FirstDay(State.Month));
            State.HubRevision = StrategicSimulationState.CurrentHubRevision;
            State.TerritorialRevision++;
            State.PoliticalRevision++;
        }

        private void RefreshHubs(int date, string previousOwner = null, string newOwner = null)
        {
            if (hubCatalog == null) return;
            var affected = previousOwner == null && newOwner == null ? State.Worlds :
                State.Worlds.Where(w => w.Owner == previousOwner || w.Owner == newOwner).ToArray();
            var plan = StrategicCalibration.PlanHubs(hubCatalog, date, graph,
                affected.Select(w => (w.Id, w.Owner, w.Inhabited)));
            foreach (var world in affected)
                if (historicalWorlds.ContainsKey(world.Id))
                    (world.Hub, world.HubOrigin) = plan.GetValueOrDefault(world.Id);
        }

        public void InitializeHistory(StrategicCatalog catalog, StrategicHistoricalEvent[] events)
        {
            if (State.Timeline.Length != 0 || State.AppliedHistory.Count != 0)
                throw new InvalidOperationException("Strategic history is already initialized.");
            ValidateHistory(events);
            BindHistory(catalog);
            State.HistoricalRevision = HistoryRevision;
            State.Timeline = events.OrderBy(item => item.Date).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
            foreach (var item in State.Timeline.Where(item => item.Date / 100 <= State.Month))
            {
                bool current = item.Date / 100 == State.Month;
                bool ongoingWar = item.Kind == StrategicEventKind.War && !State.Timeline.Any(other =>
                    other.Kind == StrategicEventKind.Peace && other.War == item.War && other.Date / 100 <= State.Month);
                if (current || ongoingWar ||
                    item.Kind is StrategicEventKind.Alliance or StrategicEventKind.Hostility or StrategicEventKind.Neutrality)
                    ResolveEvent(item);
                else
                {
                    if (item.Kind == StrategicEventKind.Peace && State.Timeline.LastOrDefault(other =>
                        other.Kind == StrategicEventKind.War && other.War == item.War && other.Date <= item.Date) is { } closed)
                    {
                        var a = Participant(closed.A, closed.AlternateA);
                        var b = Participant(closed.B, closed.AlternateB);
                        if (ActiveFaction(a) && ActiveFaction(b)) SetRelationship(a, b, StrategicRelations.Neutral);
                    }
                    State.AppliedHistory.Add(item.Id);
                }
            }
            CheckConservation();
        }

        // A played campaign keeps its version of an event and never receives a retroactive rewrite.
        public void UpgradeHistoricalSchedule(StrategicHistoricalEvent[] current)
        {
            if (State.HistoricalRevision >= HistoryRevision) return;
            ValidateHistory(current);
            var existing = State.Timeline.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var additions = current.Where(item => !existing.Contains(item.Id)).ToArray();
            State.Timeline = State.Timeline.Concat(additions).OrderBy(item => item.Date)
                .ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
            foreach (var item in additions.Where(item => item.Date / 100 <= State.Month))
                if (!State.AppliedHistory.Contains(item.Id)) State.AppliedHistory.Add(item.Id);
            State.HistoricalRevision = HistoryRevision;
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
                StrategicEventKind.Record => true,
                StrategicEventKind.Deployment => DeployHistoricalGarrison(item),
                _ => false
            };
            if (resolved && item.Kind != StrategicEventKind.Conference)
                Publish("history", item.Site, item.Label, item.Source);
            else if (!resolved && item.Kind != StrategicEventKind.Peace)
                Publish("divergence", item.Site, $"{item.Label} · no eligible participants or locations", item.Source);
        }

        private bool DeployHistoricalGarrison(StrategicHistoricalEvent item)
        {
            var conflict = War(item.War);
            if (conflict == null || !ValidPair(item.A, item.B) || !conflict.Includes(item.A) ||
                !conflict.Includes(item.B) || !worlds.TryGetValue(item.Site, out var target) ||
                target.Owner != item.B || !target.Inhabited || State.Invasions.Any(row => row.Target == target.Id))
                return false;
            var origin = State.Worlds.FirstOrDefault(world => world.Owner == item.A && world.Hub == StrategicHub.Primary) ??
                State.Worlds.FirstOrDefault(world => world.Owner == item.A);
            if (origin == null) return false;
            long size = Math.Min(conflict.Balance(item.A), StrategicCalibration.FormationPv(0, 0, 0, item.DeploymentRegiments, 0));
            if (size < 100) return false;
            conflict.Transfer(item.A, -size);
            // This formation was already at the target before the conflict. No passage or logistics hub is granted.
            OpenInvasion(origin, target, conflict.Id, 0, size, size, item.A, target.Id);
            return true;
        }

        private bool OpenHistoricalWar(StrategicHistoricalEvent item)
        {
            string attacker = Participant(item.A, item.AlternateA);
            string defender = Participant(item.B, item.AlternateB);
            return ActiveFaction(attacker) && ActiveFaction(defender) &&
                DeclareWar(item.War, attacker, defender, WarFronts(item, attacker, defender), item.FrontierDeploymentDate / 100);
        }

        private string Participant(string primary, string alternate) => ActiveFaction(primary) ? primary : alternate;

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
            }
            RefreshHubs(item.Date, item.A, item.B);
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
