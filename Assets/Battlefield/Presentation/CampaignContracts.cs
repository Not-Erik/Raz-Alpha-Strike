using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal sealed class ContractOffer
    {
        public string Id, System, Employer, Enemy, Origin;
        public string StrategicInvasion;
        public bool StrategicAttacker;
        public ContractKind Kind;
        public ContractEmployer EmployerType;
        public string Focus;
        public int[] Terms;
    }

    internal sealed class CampaignContract
    {
        public ContractOffer Offer;
        public int Scale, StartMonth, PaidMonths, TravelPayMonths;
        public bool ReturnUsed, CommandDowngrade;
        public int[] Terms, Schedule;
        public Guid[] Roster;
        public ContractTrack[] Tracks = Array.Empty<ContractTrack>();
        public ContractOutcome Outcome;
    }

    internal sealed class ContractTrack
    {
        public string Id;
        public int Month, Scale, Seed, CommandRoll, NextInitiativeReroll, TerrainPieces, TerrainShift;
        public MissionKind Mission;
        public bool Attacker;
        public ContractCommand Command;
        public TrackOutcome Outcome;
        public int Objectives, EnemyObjectives, Vp, EnemyVp;
        public long Pay, CargoBonus;
        public Guid[] Deployment;
        public int Bsp;
        public CampaignHireOffer Quote;
        public string QuoteTrack;
        public CampaignSalvageCandidate[] Salvage = Array.Empty<CampaignSalvageCandidate>();
        public CampaignSalvageLot[] SalvageLots = Array.Empty<CampaignSalvageLot>();
        public long SalvageShare;
        public CampaignHireLiability[] HireLiabilities = Array.Empty<CampaignHireLiability>();
        public ContractProcurement[] Procurement;
        public BarracksDetachment[] Detachments = Array.Empty<BarracksDetachment>();

        internal int OpposingInfantry => CommandRoll == 9 ? 2 * Scale : 0;
        internal int OpposingGroundSupportPv => CommandRoll == 10 ? 20 * Scale : 0;
        internal int BonusStrikeSelections => CommandRoll == 13 ? Scale : 0;
        internal int OpposingInitiativeBonus => CommandRoll == 14 ? 2 : 0;
        internal int ProcurementRolls => CommandRoll == 15 ? 3 : 1;
    }

    internal sealed class ContractBoard
    {
        public string System;
        public int Month;
        public ContractOffer[] Offers;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string EmptyReason;
    }

    internal sealed class ContractLedger
    {
        public ContractOffer[] Offers = Array.Empty<ContractOffer>();
        public ContractBoard[] Boards = Array.Empty<ContractBoard>();
        public CampaignContract[] Archive = Array.Empty<CampaignContract>();
        public CampaignContract Active;
        public int OfferMonth, DiscountMonth, DiscountMonths, NormalMonths, SkippedDebtEpisode = -1;
        public string OfferSystem;
    }

    internal sealed class CampaignHireLiability
    {
        public Guid Pilot, LostUnit;
        public Guid? Replacement;
        public UnitKind Kind;
        public string Variant;
    }

    internal sealed class ContractProcurement
    {
        public int Table, Row;
        public string Variant;
        public bool Adapted, Purchased;
    }

    internal sealed class CampaignTrackResult
    {
        internal string Track;
        internal int Objectives, TotalObjectives, EnemyObjectives, Vp, EnemyVp;
        internal long OpposingPermanentPv;
        internal bool UnauthorizedDestruction, Breached;
        internal CampaignPersonnelResult Personnel;
        internal WorkshopBattleDamage[] Equipment;
        internal CampaignSalvageCandidate[] Salvage;
    }

    internal readonly struct ContractSite
    {
        internal readonly string Id, Faction;
        internal readonly int Jumps;
        internal ContractSite(string id, string faction, int jumps) => (Id, Faction, Jumps) = (id, faction, jumps);
    }

    internal interface ICampaignContractCatalog
    {
        IEnumerable<ContractSite> Sites(CampaignState state);
        bool TryUnit(CampaignState state, CampaignUnit unit, bool track, out UnitDefinition definition);
        CampaignHireOffer Quote(CampaignState state, CampaignContract contract, ContractTrack track, int size, int skill, long fee, int pick);
        bool CanTravel(CampaignState state, string system);
        int HiringHall(CampaignState state);
        int HallTypeShift(CampaignState state);
    }

    internal sealed partial class CampaignContracts : ICampaignMonthlyRule
    {
        private const string ExtensionId = "contracts/registry";
        private readonly ICampaignContractCatalog catalog;
        private readonly CampaignEconomy economy;
        private readonly CampaignPersonnel personnel;
        private readonly CampaignWorkshop workshop;
        private readonly CampaignStrategic strategic;
        public string Id => "contracts";

        internal CampaignContracts(ICampaignContractCatalog catalog, CampaignEconomy economy, CampaignPersonnel personnel,
            CampaignWorkshop workshop, CampaignStrategic strategic = null) =>
            (this.catalog, this.economy, this.personnel, this.workshop, this.strategic) = (catalog, economy, personnel, workshop, strategic);

        internal static ContractLedger Read(CampaignState state)
        {
            var extension = state.Extensions.FirstOrDefault(x => x.Id == ExtensionId);
            if (extension.Id == null) return new ContractLedger();
            if (extension.Version != 1) throw new InvalidDataException("Unsupported campaign contract version.");
            var ledger = JsonConvert.DeserializeObject<ContractLedger>(extension.Payload);
            if (ledger?.Offers == null || ledger.Boards == null || ledger.Archive == null || ledger.Offers.Any(offer => !Valid(offer)) ||
                ledger.Boards.Any(board => board?.Offers == null || board.Offers.Any(offer => !Valid(offer))) ||
                ledger.Archive.Any(contract => !Valid(contract) || contract.Outcome == ContractOutcome.Open) ||
                ledger.Active != null && (!Valid(ledger.Active) || ledger.Active.Outcome != ContractOutcome.Open))
                throw new InvalidDataException("Invalid campaign contract records.");
            return ledger;
        }

        private static bool Valid(ContractOffer offer) => offer != null && !string.IsNullOrWhiteSpace(offer.Id) &&
            !string.IsNullOrWhiteSpace(offer.Employer) && !string.IsNullOrWhiteSpace(offer.System) &&
            !string.IsNullOrWhiteSpace(offer.Enemy) && offer.Employer != offer.Enemy &&
            Enum.IsDefined(typeof(ContractKind), offer.Kind) && Valid(offer.Terms);

        private static bool Valid(int[] terms) => terms?.Length == 5 &&
            terms.Select((step, i) => ContractRules.Available((ContractTerm)i, step)).All(x => x);

        private static bool Valid(CampaignContract contract) => contract != null && Valid(contract.Offer) && Valid(contract.Terms) &&
            contract.Scale is >= 1 and <= 3 && contract.Roster != null && contract.Roster.All(id => id != Guid.Empty) &&
            contract.Roster.Distinct().Count() == contract.Roster.Length &&
            contract.Schedule?.Length == ContractRules.Duration(contract.Offer.Kind) && contract.Schedule.All(count => count is >= 0 and <= 2) &&
            contract.PaidMonths >= 0 && contract.PaidMonths <= contract.Schedule.Length &&
            contract.Tracks != null && contract.Tracks.All(track => track != null && !string.IsNullOrWhiteSpace(track.Id) &&
                CampaignCalendar.Valid(track.Month) && track.Seed > 0 && track.Scale >= 1 && track.Scale <= contract.Scale &&
                (track.Procurement == null || track.Procurement.Length == track.ProcurementRolls && track.Procurement.All(entry =>
                    entry != null && entry.Table is >= 1 and <= 6 && entry.Row is >= 1 and <= 6 && (!entry.Purchased || entry.Variant != null))) &&
                track.SalvageShare >= 0 && track.SalvageLots != null && track.SalvageLots.All(lot => lot != null &&
                    lot.Id != Guid.Empty && lot.Item != null && !string.IsNullOrWhiteSpace(lot.Item.Variant) && lot.Price > 0) &&
                track.SalvageLots.Select(lot => lot.Id).Distinct().Count() == track.SalvageLots.Length &&
                track.Detachments != null && track.Detachments.All(group => group != null &&
                    group.Barracks != Guid.Empty && group.Unit != Guid.Empty && group.Pilot != Guid.Empty &&
                    track.Deployment?.Contains(group.Barracks) == true && track.Deployment.Contains(group.Unit)) &&
                track.Detachments.Select(group => group.Unit).Distinct().Count() == track.Detachments.Length &&
                Enum.IsDefined(typeof(TrackOutcome), track.Outcome)) &&
            contract.Tracks.Select(track => track.Id).Distinct().Count() == contract.Tracks.Length &&
            Enum.IsDefined(typeof(ContractOutcome), contract.Outcome);

        internal static string Encode(ContractLedger ledger) => JsonConvert.SerializeObject(ledger);

        private static void Save(CampaignMonthContext month, ContractLedger ledger) =>
            month.SetExtension("registry", 1, Encode(ledger));

        internal static CampaignContract Current(CampaignState state) => Read(state).Active;
        internal static ContractTrack Next(CampaignContract contract) =>
            contract?.Tracks.FirstOrDefault(track => track.Outcome == TrackOutcome.Pending);

        internal static bool Reserved(CampaignState state, Guid id) => Current(state)?.Roster.Contains(id) == true;
        internal static bool DeploymentLocked(CampaignState state, Guid id) => Next(Current(state))?.Deployment?.Contains(id) == true;
        internal static bool CanAssignForPendingTrack(CampaignState state)
        {
            var contract = Current(state);
            return Next(contract) is { Deployment: null } && state.PendingActions.All(action => action.RelatedId == contract.Offer.Id);
        }
        internal static bool DebtRepairOnly(CampaignState state) => Current(state) is { CommandDowngrade: true } contract &&
            contract.Tracks.Any(track => track.Month == state.Month && track.Outcome == TrackOutcome.DebtSkip);
        internal static int MaintenancePercent(CampaignState state) => Read(state).DiscountMonth == state.Month ? 20 : 100;
        private static ContractTrack RepairInterval(CampaignContract contract) => contract == null ||
            contract.Schedule.Sum() == contract.Tracks.Count(track => track.Outcome != TrackOutcome.Pending) ? null :
            contract.Tracks.LastOrDefault(track => track.Outcome != TrackOutcome.Pending);

        internal static bool RearmBlocked(CampaignState state) => RepairInterval(Current(state))?.CommandRoll == 2;
        internal static int SupportPenalty(CampaignState state, string owner)
        {
            var contract = Current(state);
            return contract?.Offer.Id == owner && RepairInterval(contract)?.CommandRoll == 11 ? 4 : 0;
        }

        internal int WorkshopPercent(CampaignState state) => state.Travel.HasValue ? 100 : catalog.HiringHall(state) switch
        {
            1 or 2 => 50, 3 => 75, _ => 100
        };

        public void Project(CampaignMonthContext month)
        {
            var state = month.Snapshot();
            if (CampaignPersonnel.Read(state).Ended) return;
            var ledger = Read(state);
            if (ledger.Active is { } contract)
            {
                if (state.Travel.HasValue)
                {
                    if (contract.TravelPayMonths < contract.Schedule.Length / 3)
                    {
                        PayTravelMonth(month, contract, receipt: false);
                        Save(month, ledger);
                    }
                    return;
                }
                if (state.LocationSystemId == contract.Offer.System)
                {
                    if (contract.PaidMonths == contract.Schedule.Length) Complete(month, ledger);
                    else OpenMonth(month, ledger, receipt: false);
                }
            }
            if (ledger.Active == null && state.Career == CampaignCareer.Mercenary) Refresh(month, ledger);
            if (state.Career == CampaignCareer.Mercenary && ledger.Active == null && ledger.DiscountMonths < 6 &&
                !state.Travel.HasValue && catalog.HiringHall(state) > 0)
            {
                ledger.DiscountMonths++;
                ledger.DiscountMonth = state.Month;
                ledger.NormalMonths = 0;
                month.Record("hall-discount", "Hiring hall maintenance discount", ExtensionId);
            }
            else if (++ledger.NormalMonths >= 3)
            {
                ledger.DiscountMonths = 0;
                ledger.NormalMonths = 3;
            }
            Save(month, ledger);
        }

        internal static string BoardBlock(CampaignState state, ContractLedger ledger)
        {
            if (state.Career != CampaignCareer.Mercenary) return "Military officers receive assignments through Orders.";
            if (CampaignPersonnel.Read(state).Ended) return "The campaign has ended.";
            if (ledger.Active != null) return "Finish the active contract before accepting another.";
            if (state.Travel.HasValue) return "Local offers resume after arrival.";
            return null;
        }

        internal static bool CurrentBoard(CampaignState state, ContractLedger ledger) =>
            ledger.OfferMonth == state.Month && ledger.OfferSystem == state.LocationSystemId;

        internal string OfferBlock(CampaignState state, ContractOffer offer)
        {
            if (state.Career == CampaignCareer.Mercenary && CampaignCreation.PublicHiringSuspended(offer.Employer, state.Month))
                return "Public mercenary hiring is suspended in the Draconis Combine.";
            if (CampaignPricing.Standing(state, offer.Employer) <= CampaignPricing.ClosedStanding) return "Employer standing is −10 or lower.";
            if (CampaignMilitary.Banned(state, offer.Employer)) return "This employer is closed to the company after a rogue departure.";
            return catalog.CanTravel(state, offer.System) ? null : "No legal route to the contract destination.";
        }

        internal ICampaignMonthlyRule RefreshOffers() => Action((project, state, ledger) =>
        {
            if (BoardBlock(state, ledger) is string issue) return issue;
            if (CurrentBoard(state, ledger))
                return "The current offer board has already been generated.";
            Refresh(project, ledger);
            return null;
        });

        private void Refresh(CampaignMonthContext project, ContractLedger ledger)
        {
            var state = project.Snapshot();
            if (state.Travel.HasValue || CurrentBoard(state, ledger)) return;
            ledger.OfferMonth = state.Month;
            ledger.OfferSystem = state.LocationSystemId;
            ledger.Boards = ledger.Boards.Where(board => board.Month == state.Month).ToArray();
            var cached = ledger.Boards.FirstOrDefault(board => board.System == state.LocationSystemId);
            if (cached != null)
            {
                ledger.Offers = cached.Offers.Where(offer => ledger.Archive.All(contract => contract.Offer.Id != offer.Id)).ToArray();
                return;
            }
            var reachable = catalog.Sites(state).ToArray();
            var sites = reachable.Where(site => CampaignPricing.Standing(state, site.Faction) > CampaignPricing.ClosedStanding &&
                !CampaignMilitary.Banned(state, site.Faction))
                .OrderBy(site => site.Jumps).ThenBy(site => site.Id, StringComparer.Ordinal).ToArray();
            var employers = sites.Where(site => !CampaignCreation.PublicHiringSuspended(site.Faction, state.Month)).ToArray();
            var offers = new List<ContractOffer>();
            var fronts = catalog is CampaignContractCatalog region ? region.Fronts(state, sites) :
                Array.Empty<(string Invasion, string System, string Employer, string Enemy, bool Attack)>();
            int grade = catalog.HiringHall(state);
            int count = grade is 1 or 2 ? 3 : grade is 3 or 4 ? 2 : 1;
            if (grade == 0 && catalog is CampaignContractCatalog local) count = local.UngradedOfferCount(state);
            for (int i = 0; i < count && employers.Length > 0; i++)
            {
                string key = "offer/" + i;
                var kind = ContractRules.Kind(Two(project, key + "/type") + catalog.HallTypeShift(state));
                var employer = ContractRules.Employer(Two(project, key + "/employer"));
                var site = employers[Pick(project, key + "/site", employers.Length)];
                var opposition = sites.Select(row => row.Faction).Where(faction => faction != site.Faction).Distinct(StringComparer.Ordinal)
                    .OrderBy(faction => faction, StringComparer.Ordinal).ToArray();
                string enemy = opposition.Length == 0 ? null : opposition[Pick(project, key + "/enemy", opposition.Length)];
                if (enemy == null && site.Faction != LocalUnitDatabase.MercenaryFactionKey) enemy = LocalUnitDatabase.MercenaryFactionKey;
                if (enemy == null) continue;
                var front = fronts.Length > 0 && i == 0 ? fronts[Pick(project, key + "/front", fronts.Length)] : default;
                if (front.Invasion != null)
                {
                    kind = front.Attack ? ContractKind.Invasion : ContractKind.Garrison;
                    enemy = front.Enemy;
                }
                var terms = Enumerable.Range(0, 5).Select(term => ContractRules.Initial((ContractTerm)term,
                    Two(project, key + "/term/" + term), kind, employer)).ToArray();
                string focus = kind == ContractKind.Expedition ? (Two(project, key + "/focus") switch
                {
                    <= 8 => "Expedition", <= 11 => "Pirate hunt", _ => "Guerrilla operation"
                }) : kind == ContractKind.Garrison && Two(project, key + "/focus") <= 5 ? "Cadre duty" : kind.ToString();
                offers.Add(new ContractOffer
                {
                    Id = CampaignEconomy.LotId(state.Id, state.Month, state.LocationSystemId + "/contract/" + i).ToString("N"),
                    System = front.System ?? site.Id, Origin = grade > 0 ? state.LocationSystemId : null, Enemy = enemy,
                    Employer = front.Employer ?? site.Faction, EmployerType = employer, Kind = kind, Focus = focus, Terms = terms,
                    StrategicInvasion = front.Invasion, StrategicAttacker = front.Attack
                });
            }
            ledger.Offers = offers.ToArray();
            string reason = offers.Count != 0 ? null : reachable.Length == 0
                ? "No system within four jumps has a verified, era-eligible employer."
                : sites.Length == 0 ? "All nearby employers are unavailable because of standing or a service ban."
                : "No eligible opposing force is available for a regional contract.";
            ledger.Boards = ledger.Boards.Append(new ContractBoard { System = state.LocationSystemId, Month = state.Month,
                Offers = ledger.Offers, EmptyReason = reason }).ToArray();
            project.Record("board", $"Contract board refreshed · {offers.Count} offer(s)", state.LocationSystemId);
        }

        private static int Pick(CampaignMonthContext project, string key, int count) =>
            count == 1 ? 0 : project.Roll(key, "Contract selection", count) - 1;

        private static int Two(CampaignMonthContext project, string key) =>
            project.Roll(key + "/a", "Contract die 1", 6) + project.Roll(key + "/b", "Contract die 2", 6);

        private sealed class Order : ICampaignMonthlyRule
        {
            private readonly Func<CampaignMonthContext, CampaignState, ContractLedger, string> apply;
            public string Id => "contracts";
            internal Order(Func<CampaignMonthContext, CampaignState, ContractLedger, string> apply) => this.apply = apply;
            public void Project(CampaignMonthContext month)
            {
                var state = month.Snapshot();
                var ledger = Read(state);
                if (apply(month, state, ledger) is string message) month.RequireResolution(message);
                else Save(month, ledger);
            }
        }
        private static ICampaignMonthlyRule Action(Func<CampaignMonthContext, CampaignState, ContractLedger, string> apply) => new Order(apply);
    }
}
