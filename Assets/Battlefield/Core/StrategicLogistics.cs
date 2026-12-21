using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicReinforcement
    {
        public string Owner, Source, Destination, Operation, Pool;
        public string[] Route;
        public int ArrivalMonth;
        public long Pv;
    }

    public sealed partial class StrategicSimulationState
    {
        public List<StrategicReinforcement> Transit = new();
    }

    public sealed partial class StrategicSimulation
    {
        private readonly Dictionary<(string Owner, string Destination), StrategicRoute> supply = new();
        private readonly Dictionary<string, StrategicJumpGraph.SupplyNetwork> supplyNetworks = new(StringComparer.Ordinal);
        private int supplyRevision = -1;
        private ILookup<string, string> hubs;

        public StrategicRoute SupplyRoute(string owner, string destination)
        {
            if (owner == null || destination == null || !worlds.ContainsKey(destination)) return null;
            if (supplyRevision != State.TerritorialRevision)
            {
                supply.Clear();
                supplyNetworks.Clear();
                hubs = State.Worlds.Where(world => world.Hub != StrategicHub.None && world.Owner != null)
                    .ToLookup(world => world.Owner, world => world.Id, StringComparer.Ordinal);
                supplyRevision = State.TerritorialRevision;
            }
            if (supply.TryGetValue((owner, destination), out var cached)) return cached;
            if (!supplyNetworks.TryGetValue(owner, out var network))
            {
                network = hubs.Contains(owner) ? new StrategicJumpGraph.SupplyNetwork(graph, hubs[owner],
                    node => SupplyNode(owner, null, node)) : null;
                supplyNetworks.Add(owner, network);
            }
            var best = network?.Route(destination);
            supply.Add((owner, destination), best);
            return best;
        }

        private bool SupplyNode(string owner, string destination, StrategicSystem node)
        {
            if (node.Connector || node.Id == destination) return true;
            if (!worlds.TryGetValue(node.Id, out var world) || world.Owner == null) return false;
            if (world.Owner == owner) return true;
            bool permitted = false;
            FriendlyTerritory(owner, world.Owner, ref permitted);
            return permitted;
        }

        public long ReinforceGarrison(string destination, long requested)
        {
            if (requested <= 0 || !worlds.TryGetValue(destination, out var world) || world.Owner == null) return 0;
            long incoming = State.Transit.Where(transfer => transfer.Destination == destination && transfer.Operation == null).Sum(transfer => transfer.Pv);
            long cap = (long)world.Capacity * State.Parameters.OrdinaryReinforcementPercent / 100;
            if (world.LastGarrisonDispatchMonth == State.Month) cap -= world.GarrisonDispatch;
            long amount = Math.Min(Math.Min(requested, cap), Math.Min(world.Capacity - world.Garrison - incoming, Available(world.Owner)));
            if (amount <= 0) return 0;
            var route = SupplyRoute(world.Owner, destination);
            SetSupply(world, route != null);
            if (route == null) return 0;
            Debit(world.Owner, amount);
            if (world.LastGarrisonDispatchMonth != State.Month) world.GarrisonDispatch = 0;
            world.LastGarrisonDispatchMonth = State.Month;
            world.GarrisonDispatch += amount;
            Dispatch(world.Owner, destination, amount, route);
            return amount;
        }

        private void Dispatch(string owner, string destination, long amount, StrategicRoute route, string operation = null, string pool = null)
        {
            int time = StrategicTransportation.Quote(route.Jumps, 1, 0).DraconisMonths;
            var transfer = new StrategicReinforcement
            {
                Owner = owner, Source = route.Nodes[0].Id, Destination = destination, Pv = amount,
                Route = route.Nodes.Select(node => node.Id).ToArray(), ArrivalMonth = CampaignCalendar.Add(State.Month, time),
                Operation = operation, Pool = pool
            };
            if (time == 0) Deliver(transfer);
            else
            {
                State.Transit.Add(transfer);
                Publish("dispatch", destination, $"{amount} PV dispatched",
                    $"From {transfer.Source}, {route.Jumps} jumps, arrives {transfer.ArrivalMonth}");
            }
        }

        private void Deliver(StrategicReinforcement transfer)
        {
            if (transfer.Operation == null)
            {
                var world = worlds[transfer.Destination];
                long accepted = world.Owner == transfer.Owner ? Math.Min(transfer.Pv, world.Capacity - world.Garrison) : 0;
                world.Regular += accepted;
                if (accepted > 0) Publish("arrival", world.Id, $"{accepted} PV arrived");
                ReturnTransfer(transfer, transfer.Pv - accepted);
                return;
            }
            long acceptedByOperation = 0;
            ReceiveOperation(transfer, ref acceptedByOperation);
            if (acceptedByOperation > 0) Publish("arrival", transfer.Destination, $"{acceptedByOperation} PV reached the offensive");
            ReturnTransfer(transfer, transfer.Pv - acceptedByOperation);
        }

        private void ReturnTransfer(StrategicReinforcement transfer, long amount)
        {
            if (amount <= 0) return;
            bool returned = false;
            RefundPool(transfer.Pool, transfer.Owner, amount, ref returned);
            if (!returned) factions[transfer.Owner].Reserve += amount;
        }

        private void SetSupply(StrategicWorldState world, bool connected)
        {
            if (world.SupplyCut == !connected) return;
            world.SupplyCut = !connected;
            Publish("supply", world.Id, connected ? "Supply restored" : "Supply Cut");
        }

        private void RevalidateTransit()
        {
            for (int i = State.Transit.Count - 1; i >= 0; i--)
            {
                var transfer = State.Transit[i];
                var world = worlds[transfer.Destination];
                bool eligible = transfer.Operation == null ? world.Owner == transfer.Owner : true;
                OperationStillActive(transfer, ref eligible);
                var route = eligible ? SupplyRoute(transfer.Owner, transfer.Destination) : null;
                if (route == null)
                {
                    State.Transit.RemoveAt(i);
                    ReturnTransfer(transfer, transfer.Pv);
                    if (transfer.Operation == null && eligible) SetSupply(world, false);
                    Publish("cancel", transfer.Destination, $"Returned {transfer.Pv} PV after reinforcement cancellation");
                    continue;
                }
                if (transfer.Operation == null) SetSupply(world, true);
                var path = route.Nodes.Select(node => node.Id).ToArray();
                if (transfer.Route.SequenceEqual(path)) continue;
                // Existing travel remains valid through an alternate path. Never arrive earlier than the original booking.
                transfer.Route = path;
                transfer.Source = path[0];
                transfer.ArrivalMonth = Math.Max(transfer.ArrivalMonth, CampaignCalendar.Add(State.Month,
                    StrategicTransportation.Quote(route.Jumps, 1, 0).DraconisMonths));
            }
        }

        partial void ArriveReinforcements()
        {
            RevalidateTransit();
            for (int i = 0; i < State.Transit.Count;)
            {
                var transfer = State.Transit[i];
                if (transfer.ArrivalMonth > State.Month) { i++; continue; }
                State.Transit.RemoveAt(i);
                Deliver(transfer);
            }
        }

        partial void AllocateReinforcements()
        {
            var active = new HashSet<string>(StringComparer.Ordinal);
            var committed = new HashSet<string>(StringComparer.Ordinal);
            ReadThreats(active, committed);
            var disputes = State.Invasions.Where(row => row.War == null).Select(row => row.Target).ToHashSet(StringComparer.Ordinal);
            foreach (var world in State.Worlds.Where(world => active.Contains(world.Id) && world.GarrisonTier >= 4)
                .OrderByDescending(world => world.GarrisonTier))
                if (!committed.Contains(world.Id))
                    ReinforceGarrison(world.Id, DefendingQuota(world));
            AllocateOperations(true);
            foreach (var world in State.Worlds)
                if (active.Contains(world.Id) && world.GarrisonTier < 4 && !committed.Contains(world.Id))
                    ReinforceGarrison(world.Id, DefendingQuota(world));
            AllocateOperations(false);
            foreach (var world in State.Worlds)
                if (!active.Contains(world.Id) && !committed.Contains(world.Id) && world.Garrison < world.Capacity)
                    ReinforceGarrison(world.Id, long.MaxValue);

            long DefendingQuota(StrategicWorldState world) => disputes.Contains(world.Id) ?
                Percent(world.Capacity, State.Parameters.DisputeDefenseReinforcementPercent) : long.MaxValue;
        }

        partial void CountDeployments(ref long total)
        {
            total = State.Transit.Sum(transfer => transfer.Pv);
            CountActiveForces(ref total);
        }

        partial void ValidateOperations()
        {
            if (State.Transit == null || State.Transit.Any(transfer => transfer == null || transfer.Pv <= 0 ||
                transfer.Owner == null || !factions.ContainsKey(transfer.Owner) || transfer.Destination == null ||
                !worlds.ContainsKey(transfer.Destination) || transfer.Route == null || transfer.Route.Length == 0 ||
                !CampaignCalendar.Valid(transfer.ArrivalMonth)))
                throw new ArgumentException("Invalid strategic reinforcement.");
            ValidateFronts();
        }

        partial void FriendlyTerritory(string owner, string other, ref bool permitted);
        partial void ReceiveOperation(StrategicReinforcement transfer, ref long delivered);
        partial void RefundPool(string pool, string owner, long amount, ref bool returned);
        partial void OperationStillActive(StrategicReinforcement transfer, ref bool eligible);
        partial void ReadThreats(HashSet<string> active, HashSet<string> committed);
        partial void AllocateOperations(bool war);
        partial void CountActiveForces(ref long total);
        partial void ValidateFronts();
    }
}
