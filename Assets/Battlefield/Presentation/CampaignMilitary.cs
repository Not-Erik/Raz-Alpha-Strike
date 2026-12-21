using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignMilitary : ICampaignMonthlyRule
    {
        internal sealed class Service
        {
            public int Since, Rank = 1, Discharge, LastUnitWindow, LastPilotWindow;
            public string Parent, Faction;
            public string[] BannedEmployers = Array.Empty<string>();
            public CampaignUnit[] FormerUnits = Array.Empty<CampaignUnit>();
            public CampaignPilot[] FormerPilots = Array.Empty<CampaignPilot>();
        }

        private const string Extension = "military/service";
        public string Id => "military";

        internal static Service Read(CampaignState state)
        {
            var extension = state.Extensions.FirstOrDefault(item => item.Id == Extension);
            if (extension.Id == null)
                return new Service
                {
                    Since = state.History.Select(row => row.Month)
                        .DefaultIfEmpty(state.Month).Min(),
                    Rank = EarnedRank(state.GeneralReputation)
                };
            var service = extension.Version == 1 ? JsonConvert.DeserializeObject<Service>(extension.Payload) : null;
            if (service == null || service.Rank is < 1 or > 3 || !CampaignCalendar.Valid(service.Since) ||
                service.Discharge != 0 && !CampaignCalendar.Valid(service.Discharge) || service.FormerUnits == null ||
                service.FormerPilots == null || service.BannedEmployers == null)
                throw new InvalidDataException("Invalid military service ledger.");
            return service;
        }

        internal static int EarnedRank(int standing) => standing >= 5 ? 3 : standing >= 3 ? 2 : 1;

        internal static int Rank(CampaignState state)
        {
            int earned = EarnedRank(state.GeneralReputation);
            int rank = Read(state).Rank;
            return rank - earned >= 2 ? rank - 1 : Math.Max(rank, earned);
        }

        internal static string RankName(int rank) => rank switch
        {
            3 => "Captain / Star Captain",
            2 => "Lieutenant / Star Commander",
            _ => "Sergeant / Point Commander"
        };

        internal static int[] Terms(int rank, bool greaterAutonomy) =>
            new[] { 7, 9, 8, greaterAutonomy ? 1 : 8, rank >= 3 ? greaterAutonomy ? 8 : 7 : greaterAutonomy ? 7 : 3 };

        internal static bool Banned(CampaignState state, string faction) =>
            state.Extensions.Any(entry => entry.Id == Extension) && Read(state).BannedEmployers.Contains(faction);

        internal static IReadOnlyList<(string Id, string Name)> Parents(CampaignState state)
        {
            // The book identifies command affiliations in the Reach era. Earlier records require dated evidence.
            if (state.Month < 315201) return new[] { ("native", "Faction command · native catalog") };
            return state.AllegianceFactionId?.ToUpperInvariant() switch
            {
                "DC" or "MUL:27" => new[] { ("dieron-1", "First Dieron Regulars"), ("benjamin-6", "Sixth Benjamin Regulars"),
                    ("sword-7", "Seventh Sword of Light"), ("ghost-11", "Eleventh Ghost") },
                "FS" or "MUL:29" => new[] { ("cavalry-3", "Third Federated Suns Armored Cavalry"), ("light-guards", "Davion Light Guards"),
                    ("crucis-1", "First Crucis Lancers"), ("robinson-1", "First Robinson Rangers") },
                "RA" or "MUL:39" => new[] { ("raven-6", "Sixth Raven Regulars") },
                _ => new[] { ("native", "Faction command · native catalog") }
            };
        }

        internal static bool DiscountsCommand(CampaignState state, CommandAbility ability)
        {
            if (state.Career != CampaignCareer.Military) return false;
            return (Read(state).Parent, ability) switch
            {
                ("dieron-1" or "sword-7" or "crucis-1", CommandAbility.EspritDeCorps) => true,
                ("robinson-1", CommandAbility.AntiMechTraining) => true,
                _ => false
            };
        }

        public void Project(CampaignMonthContext project)
        {
            var state = project.Snapshot();
            if (state.Career != CampaignCareer.Military) return;
            var service = Read(state);
            int rank = Rank(state);
            if (service.Rank != rank) project.Record("rank", RankName(rank));
            service.Rank = rank;
            Save(project, service);
        }

        internal static void Save(CampaignMonthContext project, Service service) =>
            project.SetExtension("service", 1, JsonConvert.SerializeObject(service));

        internal static ICampaignMonthlyRule Action(Func<CampaignMonthContext, CampaignState, Service, string> apply) => new Order(apply);

        private sealed class Order : ICampaignMonthlyRule
        {
            private readonly Func<CampaignMonthContext, CampaignState, Service, string> apply;
            public string Id => "military";
            internal Order(Func<CampaignMonthContext, CampaignState, Service, string> apply) => this.apply = apply;

            public void Project(CampaignMonthContext project)
            {
                var state = project.Snapshot();
                if (CampaignPersonnel.Read(state).Ended || state.Travel.HasValue || state.PendingActions.Length > 0 ||
                    CampaignContracts.Current(state) != null)
                {
                    project.RequireResolution("Career changes require a settled company without an active assignment.");
                    return;
                }
                var service = Read(state);
                if (apply(project, state, service) is string issue) project.RequireResolution(issue);
                else Save(project, service);
            }
        }
    }
}
