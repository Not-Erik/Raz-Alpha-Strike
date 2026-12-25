using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal enum CampaignEconomyAction { Buy, Sell, Recruit, Borrow, Repay, RollRequisition, Requisition }
    internal enum CampaignStockSource { Trade, Manufactured, Salvage, Recruitment }

    internal sealed class CampaignStock
    {
        public Guid Id;
        public string Variant;
        public int Skill;
        public CampaignStockSource Source;
        public long Price;
        public bool Sold;
    }

    internal sealed class CampaignMarket
    {
        public string System, Faction;
        public int Month;
        public CampaignStock[] Stock = Array.Empty<CampaignStock>();
    }

    internal sealed class CampaignLoan
    {
        public string Lender;
        public int NextDue, LastDue, Opened;
        public long Balance, Total, PaidTowardDue;
        public bool Defaulted;
    }

    internal sealed class CampaignAccounts
    {
        public CampaignMarket[] Markets = Array.Empty<CampaignMarket>();
        public CampaignLoan Loan;
        public long Debt;
        public int DebtSince, PenalizedMonths, DebtEpisode;
        public int RequisitionMonth, TableDie, RowDie;
        public bool RequisitionUsed;
        public Guid[] DamagedEquipment = Array.Empty<Guid>();
    }

    internal readonly struct CampaignEconomyOrder
    {
        internal readonly CampaignEconomyAction Action;
        internal readonly Guid Item;
        internal readonly long Amount;
        internal readonly int TableShift, RowShift;

        internal CampaignEconomyOrder(CampaignEconomyAction action, Guid item = default, long amount = 0,
            int tableShift = 0, int rowShift = 0) =>
            (Action, Item, Amount, TableShift, RowShift) = (action, item, amount, tableShift, rowShift);
    }

    internal interface ICampaignEconomyData
    {
        int? PrintedPv(string variant);
        string UnitName(string variant);
        string MarketFaction(CampaignState state);
        bool IsOfferLegal(CampaignState state, string faction, CampaignStock offer);
        CampaignMarket GenerateMarket(CampaignState state, string faction);
        CampaignPilot Recruit(CampaignState state, CampaignStock stock, string faction);
        string Requisition(CampaignState state, int tableDie, int rowDie, out string variant, out bool adapted);
    }

    internal static class CampaignPricing
    {
        internal static int PilotEpv(int skill) => skill switch
        {
            7 => 0, 6 => 2, 5 => 4, 4 => 6, 3 => 12, 2 => 18, 1 => 24, 0 => 30,
            _ => throw new ArgumentOutOfRangeException(nameof(skill))
        };

        internal static long EquipmentEpv(int printedPv) => CombatPointValue.Adjust(printedPv, 7);
        internal static long Purchase(long epv) => checked(500_000 * epv);
        internal static long Resale(long epv) => checked(250_000 * epv);
        internal static long Upkeep(long epv) => checked(60_000 * epv);
        internal static long LoanLimit(int scale) => 20_000_000L * scale;
        internal static long ContractBasePay(int scale) => 5_000_000L * scale;
        internal const int ClosedStanding = -10;
        internal static long StandingPrice(long price, int standing) => checked(price * PricePercent(standing)) / 100;
        internal static int PricePercent(int standing) => standing switch
        {
            <= -5 => 150, < 0 => 125, 0 => 100, <= 4 => 95, <= 9 => 90, _ => 85
        };

        internal static int Standing(CampaignState state, string faction) =>
            state.FactionReputation.FirstOrDefault(row => row.FactionId == faction).Reputation;
    }

    internal sealed partial class CampaignEconomy : ICampaignMonthlyRule, ICampaignTravelFunding
    {
        private const string Schema = "accounts";
        private readonly ICampaignEconomyData data;
        internal CampaignContracts Contracts { get; set; }
        public string Id => "economy";

        internal CampaignEconomy(ICampaignEconomyData data) => this.data = data;

        internal static CampaignAccounts Read(CampaignState state)
        {
            var extension = state.Extensions.FirstOrDefault(row => row.Id == "economy/accounts");
            if (extension.Id == null) return new CampaignAccounts();
            if (extension.Version != 1) throw new InvalidDataException("Unsupported campaign economy schema.");
            var result = JsonConvert.DeserializeObject<CampaignAccounts>(extension.Payload);
            if (result?.Markets == null || result.DamagedEquipment == null || result.Debt < 0 ||
                result.DebtSince != 0 && !CampaignCalendar.Valid(result.DebtSince) || result.PenalizedMonths < 0 ||
                result.Debt > 0 && (!CampaignCalendar.Valid(result.DebtSince) || result.DebtSince > state.Month) ||
                result.Markets.Any(row => row?.Stock == null || string.IsNullOrWhiteSpace(row.System) ||
                    !CampaignCalendar.Valid(row.Month) || row.Month > state.Month ||
                    row.Stock.Any(stock => stock == null || stock.Id == Guid.Empty || stock.Price < 0 ||
                        !Enum.IsDefined(typeof(CampaignStockSource), stock.Source) ||
                        (stock.Source == CampaignStockSource.Recruitment ? stock.Skill is < 0 or > 7 :
                            string.IsNullOrWhiteSpace(stock.Variant))) ||
                    row.Stock.Select(stock => stock.Id).Distinct().Count() != row.Stock.Length) ||
                result.Markets.Select(row => row.System).Distinct(StringComparer.Ordinal).Count() != result.Markets.Length ||
                result.RequisitionMonth != 0 && (!CampaignCalendar.Valid(result.RequisitionMonth) ||
                    result.RequisitionMonth > state.Month || result.TableDie is < 1 or > 6 || result.RowDie is < 1 or > 6) ||
                result.Loan is { } loan && (loan.Balance <= 0 || loan.Total < loan.Balance || !CampaignCalendar.Valid(loan.Opened) ||
                    !CampaignCalendar.Valid(loan.NextDue) || !CampaignCalendar.Valid(loan.LastDue) ||
                    loan.NextDue <= loan.Opened || loan.PaidTowardDue < 0 || loan.PaidTowardDue > loan.Total || string.IsNullOrWhiteSpace(loan.Lender)))
                throw new InvalidDataException("Invalid campaign economy records.");
            return result;
        }

        private static void Save(CampaignMonthContext project, CampaignAccounts ledger) =>
            project.SetExtension(Schema, 1, JsonConvert.SerializeObject(ledger, Formatting.None));

        internal CampaignMarket Market(CampaignState state) => Market(state, Read(state));

        internal long OfferPrice(CampaignState state, CampaignMarket market, CampaignStock stock) =>
            stock.Source == CampaignStockSource.Recruitment ? stock.Price :
                CampaignPricing.StandingPrice(stock.Price, CampaignPricing.Standing(state, market.Faction));

        internal void Initialize(CampaignState state)
        {
            if (data.MarketFaction(state) == null) return;
            var ledger = new CampaignAccounts();
            StoreMarket(ledger, Market(state, ledger));
            state.Extensions = state.Extensions.Append(new CampaignExtension { Id = "economy/accounts", Version = 1,
                Payload = JsonConvert.SerializeObject(ledger, Formatting.None) }).ToArray();
        }

        private CampaignMarket Market(CampaignState state, CampaignAccounts ledger)
        {
            string faction = data.MarketFaction(state);
            var cached = ledger.Markets.FirstOrDefault(row => row.System == state.LocationSystemId && row.Month == state.Month);
            if (cached != null && cached.Faction == faction && !state.Travel.HasValue) return cached;
            if (faction == null || state.Travel.HasValue)
                return new CampaignMarket { System = state.LocationSystemId, Month = state.Month };
            return data.GenerateMarket(state, faction);
        }

        private static void StoreMarket(CampaignAccounts ledger, CampaignMarket market) =>
            ledger.Markets = ledger.Markets.Where(row => row.System != market.System).Append(market)
                .OrderBy(row => row.System, StringComparer.Ordinal).ToArray();

        internal long? EquipmentEpv(string variant) => data.PrintedPv(variant) is int pv && pv > 0 ? CampaignPricing.EquipmentEpv(pv) : null;
        internal string UnitName(string variant) => data.UnitName(variant);
        internal CampaignPilot PreviewRecruit(CampaignState state, CampaignMarket market, CampaignStock stock) =>
            data.Recruit(state, stock, market.Faction);
        internal long? Maintenance(CampaignState state) => MaintenanceBreakdown(state)?.Cost;

        private CampaignMaintenance? MaintenanceBreakdown(CampaignState state)
        {
            var personnel = CampaignPersonnel.Read(state);
            var inactive = personnel.Records.Where(record => record.Dead || record.Temporary || record.Departed).ToArray();
            var excludedPilots = inactive.Select(record => record.PilotId).ToHashSet();
            var hiredUnits = inactive.Where(record => record.Temporary).Select(record => record.HireUnit).ToHashSet();
            var pilots = state.Pilots.Where(pilot => !excludedPilots.Contains(pilot.Id)).ToArray();
            long pilotEpv = pilots.Sum(pilot => (long)CampaignPricing.PilotEpv(pilot.Skill));
            int equipment = 0;
            long equipmentEpv = 0;
            foreach (var unit in state.Units)
            {
                if (hiredUnits.Contains(unit.Id)) continue;
                if (EquipmentEpv(unit.VariantId) is not long epv) return null;
                equipment++;
                equipmentEpv = checked(equipmentEpv + epv);
            }
            return new CampaignMaintenance(equipment, pilots.Length, equipmentEpv, pilotEpv,
                CampaignPricing.Upkeep(equipmentEpv), CampaignPricing.Upkeep(pilotEpv), CampaignContracts.MaintenancePercent(state));
        }
        public void Project(CampaignMonthContext month)
        {
            var state = month.Snapshot();
            var ledger = Read(state);
            RepayDebtFromIncome(month, ledger, month.ProjectedIncome);
            month.Maintenance = MaintenanceBreakdown(state);
            if (month.Maintenance is { } upkeep)
                month.MaintenancePaid = PayOperatingCost(month, ledger, upkeep.Cost, "Maintenance");
            else month.RequireResolution("A unit's verified printed PV is missing. Restore its database entry before advancing.");
            AgeDebt(month, ledger);
            Installment(month, ledger);
            if (!state.Travel.HasValue && data.MarketFaction(state) != null)
            {
                var market = Market(state, ledger);
                StoreMarket(ledger, market);
                month.Record("market", "Local market refreshed", market.System);
            }
            Save(month, ledger);
        }

        internal static long EmployerFare(CampaignContract agreement, long gross) =>
            agreement == null ? 0 : gross * ContractRules.Value(ContractTerm.Transport, agreement.Terms[1]) / 100;

        internal static string TravelBlock(CampaignState state, CampaignContract agreement)
        {
            if (CampaignPersonnel.Read(state).Ended) return "The commander was killed. This campaign has ended.";
            var active = CampaignContracts.Current(state);
            if (active != null && (agreement == null || active.StartMonth != 0))
                return "Travel is restricted to the active contract destination.";
            if (state.Career == CampaignCareer.Military && agreement == null)
                return "Military travel requires orders or an authorized return.";
            return null;
        }

        public void ProjectFare(CampaignMonthContext project, long amount, string destinationId)
        {
            var state = project.Snapshot();
            var agreement = CampaignContracts.FareAgreement(state, destinationId);
            if (TravelBlock(state, agreement) is string issue)
            {
                project.RequireResolution(issue);
                return;
            }
            var ledger = Read(state);
            if (agreement != null && amount > 0)
            {
                long reimbursement = EmployerFare(agreement, amount);
                if (reimbursement > 0) project.Record("covered-fare", $"Employer covers {reimbursement:N0} C-Bills of transportation", destinationId);
                PayOperatingCost(project, ledger, amount - reimbursement, "Transportation", destinationId);
                Save(project, ledger);
                if (Contracts != null) project.ApplyModule(Contracts.NoteFare(agreement.Offer.Id, amount));
            }
            else
            {
                PayOperatingCost(project, ledger, amount, "Transportation", destinationId);
                Save(project, ledger);
            }
        }

        private static int Age(int from, int now) => (now / 100 - from / 100) * 12 + now % 100 - from % 100;

        private static long PayOperatingCost(CampaignMonthContext project, CampaignAccounts ledger, long amount, string label, string related = null)
        {
            long cash = Math.Min(amount, Math.Max(0, project.ProjectedBalance));
            long shortfall = amount - cash;
            if (shortfall != 0 && ledger.Debt > 0 && Age(ledger.DebtSince, project.Month) >= 6)
            {
                project.RequireResolution("Warchest Debt is at its six-month borrowing limit. Raise funds or clear the debt.");
                return 0;
            }
            if (cash > 0) project.Post("operating-cost", label, -cash, related);
            if (shortfall == 0) return cash;
            if (ledger.Debt == 0) { ledger.DebtSince = project.Month; ledger.DebtEpisode++; }
            ledger.Debt = checked(ledger.Debt + shortfall);
            project.Record("debt-draw", $"Warchest Debt covered {shortfall:N0} C-Bills of {label.ToLowerInvariant()}", related);
            return cash;
        }

        private static void RepayDebtFromIncome(CampaignMonthContext project, CampaignAccounts ledger, long income, string key = "warchest-repayment")
        {
            long payment = Math.Min(ledger.Debt, income / 2 + income % 2);
            if (payment <= 0) return;
            project.Post(key, "Mandatory Warchest Debt repayment", -payment);
            ReduceDebt(ledger, payment);
        }

        private static void ReduceDebt(CampaignAccounts ledger, long payment)
        {
            ledger.Debt -= payment;
            if (ledger.Debt != 0) return;
            ledger.DebtSince = 0;
            ledger.PenalizedMonths = 0;
        }

        private static void AgeDebt(CampaignMonthContext project, CampaignAccounts ledger)
        {
            if (ledger.Debt == 0) return;
            int periods = Age(ledger.DebtSince, project.Month) / 6;
            if (periods <= ledger.PenalizedMonths) return;
            project.ChangeReputation(ledger.PenalizedMonths - periods);
            ledger.PenalizedMonths = periods;
            project.Record("debt-reputation", "Prolonged Warchest Debt lowered General Reputation");
        }

        private sealed class Repayment : ICampaignMonthlyRule
        {
            private readonly long amount;
            private readonly string key;
            public string Id => "economy";
            internal Repayment(long amount, string key) => (this.amount, this.key) = (amount, key);
            public void Project(CampaignMonthContext project)
            {
                var ledger = Read(project.Snapshot());
                RepayDebtFromIncome(project, ledger, amount, key);
                Save(project, ledger);
            }
        }

        internal ICampaignMonthlyRule RepayReceiptDebt(long amount, string key = "contract-debt") => new Repayment(amount, key);

        internal ICampaignMonthlyRule CombatIncome(long amount, string trackId) => new IncomeReceipt(this, amount, trackId, "Track combat pay");
        internal ICampaignMonthlyRule Receipt(long amount, string label, string reference) => new IncomeReceipt(this, amount, reference, label);

        private sealed class IncomeReceipt : ICampaignMonthlyRule
        {
            private readonly CampaignEconomy economy;
            private readonly long amount;
            private readonly string reference, label;
            public string Id => economy.Id;
            internal IncomeReceipt(CampaignEconomy economy, long amount, string reference, string label) =>
                (this.economy, this.amount, this.reference, this.label) = (economy, amount, reference, label);
            public void Project(CampaignMonthContext project)
            {
                if (amount == 0) return;
                var ledger = Read(project.Snapshot());
                project.Post(label == "Track combat pay" ? "combat-pay" : "workshop-receipt/" + reference, label, amount, reference);
                RepayDebtFromIncome(project, ledger, amount);
                Save(project, ledger);
            }
        }

        internal ICampaignMonthlyRule Action(CampaignEconomyOrder order) => new Transaction(this, order);

        private sealed class Transaction : ICampaignMonthlyRule
        {
            private readonly CampaignEconomy economy;
            private readonly CampaignEconomyOrder order;
            public string Id => economy.Id;
            internal Transaction(CampaignEconomy economy, CampaignEconomyOrder order) => (this.economy, this.order) = (economy, order);
            public void Project(CampaignMonthContext project) => economy.ProjectOrder(project, order);
        }

        private void ProjectOrder(CampaignMonthContext project, CampaignEconomyOrder order)
        {
            var state = project.Snapshot();
            var ledger = Read(state);
            if (CampaignPersonnel.Read(state).Ended)
            {
                project.RequireResolution("The commander was killed. This campaign has ended.");
                return;
            }
            string issue = order.Action switch
            {
                CampaignEconomyAction.Sell => Sell(project, state, ledger, order.Item),
                CampaignEconomyAction.Buy or CampaignEconomyAction.Recruit => Buy(project, state, ledger, order),
                CampaignEconomyAction.Borrow => Borrow(project, state, ledger, order.Amount),
                CampaignEconomyAction.Repay => Repay(project, ledger, order.Amount),
                CampaignEconomyAction.RollRequisition => RollRequisition(project, state, ledger),
                CampaignEconomyAction.Requisition => Requisition(project, state, ledger, order),
                _ => "Unknown campaign transaction."
            };
            if (issue != null) project.RequireResolution(issue);
            else Save(project, ledger);
        }

        private string TradeBlock(CampaignState state, CampaignAccounts ledger)
        {
            if (state.Travel.HasValue || data.MarketFaction(state) is not string host) return "There is no verified local market here.";
            if (CampaignContracts.DebtRepairOnly(state)) return "Only equipment repairs are permitted in this debt interval.";
            if (state.PendingActions.Length != 0) return "Finish pending campaign actions before buying or recruiting.";
            if (ledger.Debt > 0) return "Clear Warchest Debt before buying or recruiting.";
            return CampaignPricing.Standing(state, host) <= CampaignPricing.ClosedStanding ? "Local faction standing closes purchases." : null;
        }

        private string Buy(CampaignMonthContext project, CampaignState state, CampaignAccounts ledger, CampaignEconomyOrder order)
        {
            if (TradeBlock(state, ledger) is string issue) return issue;
            var market = Market(state, ledger);
            var entry = market.Stock.FirstOrDefault(row => row.Id == order.Item && !row.Sold);
            bool recruit = order.Action == CampaignEconomyAction.Recruit;
            if (entry == null || (entry.Source == CampaignStockSource.Recruitment) != recruit)
                return "This offer is no longer available.";
            if (!recruit && state.Career == CampaignCareer.Military) return "Regular military equipment uses requisitions.";
            if (state.Units.Any(unit => unit.Id == entry.Id) || state.Pilots.Any(pilot => pilot.Id == entry.Id))
                return "This offer has already been acquired.";
            if (!data.IsOfferLegal(state, market.Faction, entry)) return "This offer is restricted by current availability or standing.";
            long price = OfferPrice(state, market, entry);
            if (price > state.Treasury) return "The treasury cannot cover this purchase.";
            if (price > 0) project.Post("purchase", recruit ? "Pilot recruitment" : "Equipment purchase", -price,
                entry.Variant ?? entry.Id.ToString("N"));
            if (recruit)
            {
                var pilot = data.Recruit(state, entry, market.Faction);
                project.SetRoster(state.Units, state.Pilots.Append(pilot).ToArray());
                project.Record("hire", "Recruited " + pilot.Name, pilot.Id.ToString("N"));
                project.ApplyModule(new CampaignPersonnel(null).RegisterRecruit(pilot));
            }
            else AddEquipment(project, state, entry.Id, entry.Variant);
            entry.Sold = true;
            StoreMarket(ledger, market);
            return null;
        }

        private string Sell(CampaignMonthContext project, CampaignState state, CampaignAccounts ledger, Guid id)
        {
            if (state.Career == CampaignCareer.Military) return "State-owned military equipment cannot be sold on the civilian market.";
            if (state.Travel.HasValue || data.MarketFaction(state) == null) return "There is no verified local market here.";
            var unit = state.Units.FirstOrDefault(row => row.Id == id);
            if (unit.Id == Guid.Empty) return "This equipment is no longer owned.";
            if (CampaignContracts.Reserved(state, id)) return "The equipment is reserved on the signed contract roster.";
            if (CampaignPersonnel.Read(state).Records.Any(record => record.Temporary && record.HireUnit == id))
                return "Contract-hire equipment cannot be sold.";
            if (ledger.DamagedEquipment.Contains(id) || CampaignWorkshop.BlocksSale(state, id)) return "Repair this equipment before selling it.";
            if (EquipmentEpv(unit.VariantId) is not long epv) return "The equipment has no verified printed PV.";
            long price = CampaignPricing.Resale(epv);
            project.Post("sale", "Sold " + data.UnitName(unit.VariantId), price, id.ToString("N"));
            RepayDebtFromIncome(project, ledger, price);
            project.SetRoster(state.Units.Where(row => row.Id != id).ToArray(), state.Pilots);
            if (unit.PilotId is Guid pilotId) project.ApplyModule(new CampaignPersonnel(null).ReleaseOnSale(pilotId, unit.VariantId));
            return null;
        }

        private void AddEquipment(CampaignMonthContext project, CampaignState state, Guid id, string variant)
        {
            project.SetRoster(state.Units.Append(new CampaignUnit { Id = id, VariantId = variant }).ToArray(), state.Pilots);
            project.Record("asset", "Acquired " + data.UnitName(variant), id.ToString("N"));
        }

        internal static Guid LotId(Guid campaign, int month, string key)
        {
            using var sha = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(campaign.ToString("N") + "/" + month.ToString(CultureInfo.InvariantCulture) + "/" + key);
            return new Guid(sha.ComputeHash(bytes).AsSpan(0, 16));
        }
    }
}
