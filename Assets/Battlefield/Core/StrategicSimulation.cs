using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed class StrategicWorldState
    {
        public string Id, Owner;
        public string[] Claimants;
        public bool Inhabited, SupplyCut;
        public int Economy, GarrisonTier, Capacity, Gross, RecoveryMonth;
        public int LastGarrisonDispatchMonth;
        public long GarrisonDispatch;
        public long Militia, Regular;
        public long Garrison => Militia + Regular;
        public StrategicHub Hub;
        public StrategicHubOrigin HubOrigin;
        public StrategicEvidence EconomyEvidence, GarrisonEvidence;
    }

    public sealed class StrategicMilitaryState
    {
        public string Id;
        public long Reference, Reserve, OtherCommitments, DisplacedMilitia, Gross, Net;
        public StrategicEvidence Evidence;
    }

    public sealed class StrategicNews
    {
        public int Month;
        public string Kind, System, Summary, Detail;
    }

    public sealed partial class StrategicSimulationState
    {
        public const int Schema = 1;
        public int Version = Schema, Month;
        public uint Random;
        public long OpeningPv, ProducedPv, LostPv;
        public int TerritorialRevision, PoliticalRevision;
        public const int CurrentHubRevision = 2;
        public int HubRevision;
        public StrategicParameters Parameters = new();
        public StrategicWorldState[] Worlds = Array.Empty<StrategicWorldState>();
        public StrategicMilitaryState[] Factions = Array.Empty<StrategicMilitaryState>();
        public List<StrategicNews> News = new();
    }

    /// <summary>Independent monthly PV ledger. Campaign callers advance a detached save projection.</summary>
    public sealed partial class StrategicSimulation
    {
        public StrategicSimulationState State { get; }
        private readonly StrategicJumpGraph graph;
        private readonly Dictionary<string, StrategicWorldState> worlds;
        private readonly Dictionary<string, StrategicMilitaryState> factions;
        private readonly Dictionary<string, long> production = new(StringComparer.Ordinal);

        public static StrategicSimulationState Open(StrategicCatalog catalog, StrategicJumpGraph graph, int month, uint seed,
            StrategicParameters parameters = null)
        {
            if (seed == 0) throw new ArgumentOutOfRangeException(nameof(seed));
            parameters ??= new StrategicParameters();
            var calibration = new StrategicCalibration(catalog, CampaignCalendar.FirstDay(month), parameters, graph);
            var state = new StrategicSimulationState
            {
                Month = month, Random = seed, Parameters = parameters, HubRevision = StrategicSimulationState.CurrentHubRevision,
                Worlds = calibration.Systems.Select(world => new StrategicWorldState
                {
                    Id = world.Id, Owner = world.Owner, Claimants = world.Claimants, Economy = world.Economy, Inhabited = world.Inhabited,
                    GarrisonTier = world.Garrison, Capacity = parameters.GarrisonCapacity[world.Garrison],
                    Gross = world.GrossOverride ?? parameters.GrossProduction[world.Economy],
                    Militia = world.InitialGarrison - world.InitialRegular, Regular = world.InitialRegular, Hub = world.Hub,
                    HubOrigin = world.HubOrigin, EconomyEvidence = world.EconomyEvidence, GarrisonEvidence = world.GarrisonEvidence
                }).ToArray(),
                Factions = calibration.Factions.Select(faction => new StrategicMilitaryState
                {
                    Id = faction.Id, Reserve = faction.OpeningReserves, Reference = faction.Reference,
                    OtherCommitments = faction.OpeningOperations, Evidence = faction.Evidence
                }).ToArray()
            };
            var simulation = new StrategicSimulation(state, graph, initializing: true);
            state.OpeningPv = simulation.TotalPv();
            simulation.ReadProduction();
            return state;
        }

        public StrategicSimulation(StrategicSimulationState state, StrategicJumpGraph graph) : this(state, graph, false) { }

        private StrategicSimulation(StrategicSimulationState state, StrategicJumpGraph graph, bool initializing)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            this.graph = graph ?? throw new ArgumentNullException(nameof(graph));
            if (state.Version != StrategicSimulationState.Schema || !CampaignCalendar.Valid(state.Month) || state.Random == 0)
                throw new ArgumentException("Invalid strategic snapshot.");
            state.Parameters.Validate();
            worlds = state.Worlds.ToDictionary(world => world.Id, StringComparer.Ordinal);
            factions = state.Factions.ToDictionary(faction => faction.Id, StringComparer.Ordinal);
            if (worlds.Values.Any(world => world.Militia < 0 || world.Regular < 0 || world.Garrison > world.Capacity || world.Gross < 0 ||
                    world.Owner != null && !factions.ContainsKey(world.Owner)) ||
                factions.Values.Any(faction => faction.Reserve < 0 || faction.OtherCommitments < 0 || faction.Reference < 0))
                throw new ArgumentException("Invalid strategic military balances.");
            ValidateOperations();
            if (!initializing) CheckConservation();
        }

        public bool Advance(int month)
        {
            if (month == State.Month) return false;
            if (month != CampaignCalendar.Add(State.Month, 1))
                throw new ArgumentException("Strategic time advances by exactly one month.", nameof(month));
            State.Month = month;
            ApplyHistoricalEvents();
            ArriveReinforcements();
            int activeBeforeCombat = State.Invasions.Count;
            ResolveInvasions();
            if (State.Invasions.Count != activeBeforeCombat) RevalidateTransit();
            ReadProduction();
            production.Clear();
            foreach (var faction in State.Factions)
            {
                production.Add(faction.Id, faction.Net);
                State.ProducedPv += faction.Net;
            }
            AllocateReinforcements();
            StartOffensives();
            foreach (var faction in State.Factions) faction.Reserve += production[faction.Id];
            production.Clear();
            CheckConservation();
            return true;
        }

        private void ReadProduction()
        {
            foreach (var faction in State.Factions) faction.Gross = faction.Net = 0;
            foreach (var world in State.Worlds)
            {
                if (world.Owner == null || !world.Inhabited) continue;
                if (world.RecoveryMonth != 0 && CampaignCalendar.Add(world.RecoveryMonth, 3) == State.Month)
                    Publish("recovery", world.Id, "Industrial recovery complete");
                var faction = factions[world.Owner];
                faction.Gross += GrossAt(world, State.Month);
                faction.Net += NetAt(world, State.Month);
            }
        }

        private static long GrossAt(StrategicWorldState world, int month)
        {
            int percentage = world.RecoveryMonth == 0 ? 100 :
                Math.Clamp((MonthsBetween(world.RecoveryMonth, month) + 1) * 25, 25, 100);
            return (long)world.Gross * percentage / 100;
        }

        public static long NetAt(StrategicWorldState world, int month) => GrossAt(world, month) / 2;

        private static int MonthsBetween(int from, int to) => (to / 100 - from / 100) * 12 + to % 100 - from % 100;

        private long Available(string owner) => production.GetValueOrDefault(owner) + factions[owner].Reserve;

        private void Debit(string owner, long amount)
        {
            if (amount < 0 || amount > Available(owner)) throw new InvalidOperationException("Strategic account cannot fund this operation.");
            long current = Math.Min(amount, production.GetValueOrDefault(owner));
            if (current > 0) production[owner] -= current;
            factions[owner].Reserve -= amount - current;
        }

        public long TotalPv()
        {
            long deployed = 0;
            CountDeployments(ref deployed);
            return checked(State.Worlds.Sum(world => world.Garrison) +
                State.Factions.Sum(faction => faction.Reserve + faction.OtherCommitments) + deployed);
        }

        public void CheckConservation()
        {
            if (TotalPv() != checked(State.OpeningPv + State.ProducedPv - State.LostPv))
                throw new InvalidOperationException("Strategic PV conservation failed.");
        }

        private int Roll(int faces)
        {
            uint value = State.Random, range = (uint)faces;
            uint bound = uint.MaxValue - uint.MaxValue % range;
            do
            {
                value ^= value << 13;
                value ^= value >> 17;
                value ^= value << 5;
            } while (value > bound);
            State.Random = value;
            return (int)((value - 1) % range) + 1;
        }

        private void Publish(string kind, string system, string summary, string detail = null)
        {
            State.News.Add(new StrategicNews { Month = State.Month, Kind = kind, System = system, Summary = summary, Detail = detail });
        }

        partial void ValidateOperations();
        partial void ApplyHistoricalEvents();
        partial void ArriveReinforcements();
        partial void ResolveInvasions();
        partial void AllocateReinforcements();
        partial void StartOffensives();
        partial void CountDeployments(ref long total);
    }
}
