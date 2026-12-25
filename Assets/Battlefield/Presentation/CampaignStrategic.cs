using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignStrategic : ICampaignMonthlyRule
    {
        internal const string Extension = "atlas-war/simulation";
        private readonly StrategicCatalog catalog;
        private readonly StrategicJumpGraph graph;
        private readonly StrategicHistoricalEvent[] events;
        public string Id => "atlas-war";

        internal CampaignStrategic(StrategicCatalog catalog, StrategicJumpGraph graph, StrategicHistoricalEvent[] timeline = null)
        {
            this.catalog = catalog;
            this.graph = graph;
            events = timeline ?? LoadTimeline();
        }

        internal static StrategicHistoricalEvent[] BaselineTimeline()
        {
            var baseline = Resources.Load<TextAsset>("StrategicHistoricalEvents");
            return JsonConvert.DeserializeObject<StrategicHistoricalEvent[]>(baseline == null ? "[]" : baseline.text);
        }

        internal static StrategicHistoricalEvent[] MergeTimeline(StrategicHistoricalEvent[] baseline, StrategicHistoricalEvent[] overrides)
        {
            StrategicSimulation.ValidateHistory(overrides);
            var replaced = overrides.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var result = baseline.Where(item => !replaced.Contains(item.Id)).Concat(overrides).ToArray();
            StrategicSimulation.ValidateHistory(result);
            return result;
        }

        internal static StrategicHistoricalEvent[] LoadTimeline() => MergeTimeline(BaselineTimeline(), StrategicOverrides.Load().Events);

        internal static StrategicSimulationState Read(CampaignState campaign)
        {
            var row = campaign.Extensions.FirstOrDefault(x => x.Id == Extension);
            if (row.Id == null) return null;
            if (row.Version != StrategicSimulationState.Schema)
                throw new InvalidDataException("Unsupported strategic campaign save version.");
            var state = JsonConvert.DeserializeObject<StrategicSimulationState>(row.Payload);
            if (state == null || state.Version != row.Version || state.Tracks == null || state.Timeline == null || state.AppliedHistory == null)
                throw new InvalidDataException("Invalid strategic campaign save.");
            return state;
        }

        private StrategicSimulation Open(CampaignState campaign, int month)
        {
            var saved = Read(campaign);
            uint seed = BitConverter.ToUInt32(campaign.Id.ToByteArray(), 0) ^ 0x8531B58Bu;
            var simulation = new StrategicSimulation(saved ?? StrategicSimulation.Open(catalog, graph, month, seed == 0 ? 1 : seed), graph);
            if (saved == null) simulation.InitializeHistory(catalog, events);
            else
            {
                simulation.BindHistory(catalog);
                simulation.UpgradeHistoricalSchedule(events);
            }
            return simulation;
        }

        internal StrategicSimulationState Opening(CampaignState campaign) => Open(campaign, campaign.Month).State;

        public void Project(CampaignMonthContext month)
        {
            var campaign = month.Snapshot();
            var simulation = Open(campaign, CampaignCalendar.Add(campaign.Month, -1));
            if (simulation.Advance(campaign.Month)) Save(month, simulation.State);
        }

        internal void Settle(CampaignMonthContext month, CampaignState campaign, ContractOffer offer,
            string track, int outcome, long permanentLoss)
        {
            if (offer.StrategicInvasion == null || !campaign.Extensions.Any(row => row.Id == Extension)) return;
            var simulation = Open(campaign, campaign.Month);
            if (simulation.SettleTrack(track, offer.StrategicInvasion, offer.StrategicAttacker, outcome, permanentLoss))
                month.ApplyModule(new StrategicSettlement(this, simulation.State));
        }

        internal static string Encode(StrategicSimulationState state) => JsonConvert.SerializeObject(state);

        private static void Save(CampaignMonthContext context, StrategicSimulationState state) =>
            context.SetExtension("simulation", StrategicSimulationState.Schema, Encode(state));

        private sealed class StrategicSettlement : ICampaignMonthlyRule
        {
            private readonly StrategicSimulationState state;
            public string Id { get; }
            internal StrategicSettlement(CampaignStrategic rules, StrategicSimulationState state) => (Id, this.state) = (rules.Id, state);
            public void Project(CampaignMonthContext month) => Save(month, state);
        }
    }
}
