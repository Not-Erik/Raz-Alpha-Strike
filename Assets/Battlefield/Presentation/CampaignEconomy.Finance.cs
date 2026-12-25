using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignEconomy
    {
        internal const int RequiredLoanReputation = 1, LoanDefaultImpact = -1, LoanMonths = 12;
        internal static long LoanTotal(long principal) => checked(principal + principal / 5 + (principal % 5 == 0 ? 0 : 1));
        internal static long LoanInstallment(long total) => (total + LoanMonths - 1) / LoanMonths;
        // Save v1 stores the total. Invert the rounded 20% charge to recover the original principal.
        internal static long LoanPrincipal(long total) => total - total / 6 - (total % 6 == 0 ? 0 : 1);
        internal string LocalLender(CampaignState state) =>
            !state.Travel.HasValue && data.MarketFaction(state) is string lender && lender.StartsWith("mul:", StringComparison.Ordinal)
                ? lender : null;

        internal string LoanBlock(CampaignState state)
        {
            if (state.Career != CampaignCareer.Mercenary) return "Voluntary loans require a mercenary career.";
            var ledger = Read(state);
            if (ledger.Loan != null) return "Only one voluntary loan can remain outstanding.";
            if (LocalLender(state) is not string lender)
                return "No verified lending faction is available at this system.";
            if (CampaignPricing.Standing(state, lender) < 0) return "Lending faction standing must be nonnegative.";
            if (state.GeneralReputation < RequiredLoanReputation)
                return $"A loan requires General Reputation {RequiredLoanReputation:+0;-0;0} or higher.";
            if (string.IsNullOrEmpty(state.AllegianceFactionId) ||
                CampaignPricing.Standing(state, state.AllegianceFactionId) < RequiredLoanReputation)
                return $"A loan requires affiliated-faction standing {RequiredLoanReputation:+0;-0;0} or higher.";
            return null;
        }

        private string Borrow(CampaignMonthContext project, CampaignState state, CampaignAccounts ledger, long amount)
        {
            if (LoanBlock(state) is string issue) return issue;
            if (amount <= 0 || amount > CampaignPricing.LoanLimit(state.Scale))
                return "Enter a principal within the current Scale loan limit.";
            var lender = data.MarketFaction(state);
            long total = LoanTotal(amount);
            ledger.Loan = new CampaignLoan
            {
                Lender = lender, Balance = total, Total = total, Opened = state.Month,
                NextDue = CampaignCalendar.Add(state.Month, 1), LastDue = CampaignCalendar.Add(state.Month, LoanMonths)
            };
            project.Post("loan-principal", "Voluntary loan principal", amount, lender);
            RepayDebtFromIncome(project, ledger, amount);
            project.Record("loan-interest", $"One-time interest {total - amount:N0} C-Bills", lender);
            return null;
        }

        internal static long LoanDue(CampaignLoan loan) => loan == null ? 0 :
            loan.Defaulted || loan.NextDue >= loan.LastDue ? loan.Balance :
            Math.Min(loan.Balance, Math.Max(0, LoanInstallment(loan.Total) - loan.PaidTowardDue));

        private static string Repay(CampaignMonthContext project, CampaignAccounts ledger, long amount)
        {
            long principal = ledger.Debt > 0 ? ledger.Debt : ledger.Loan?.Balance ?? 0;
            if (principal == 0) return "There is no outstanding debt to repay.";
            if (amount <= 0 || amount > principal || amount > project.ProjectedBalance)
                return "Enter a payment within the outstanding balance and available cash.";
            if (ledger.Debt > 0)
            {
                project.Post("voluntary-debt-repayment", "Extra Warchest Debt repayment", -amount);
                ReduceDebt(ledger, amount);
            }
            else
            {
                project.Post("loan-extra-repayment", "Voluntary loan repayment", -amount, ledger.Loan.Lender);
                var loan = ledger.Loan;
                if (!loan.Defaulted) loan.PaidTowardDue += Math.Min(amount, LoanDue(loan));
                loan.Balance -= amount;
                if (loan.Balance == 0) ledger.Loan = null;
            }
            return null;
        }

        private void Installment(CampaignMonthContext project, CampaignAccounts ledger)
        {
            var loan = ledger.Loan;
            if (loan == null || loan.Defaulted || loan.NextDue > project.Month) return;
            long due = LoanDue(loan);
            long cash = Math.Max(0, project.ProjectedBalance);
            long payment = Math.Min(cash, due);
            project.InstallmentDue = due;
            project.InstallmentPaid = payment;
            if (payment != 0)
            {
                project.Post("loan-installment", "Voluntary loan installment", -payment, loan.Lender);
                loan.Balance -= payment;
            }
            if (loan.Balance == 0) { ledger.Loan = null; return; }
            if (payment < due)
            {
                loan.Defaulted = true;
                project.ChangeReputation(LoanDefaultImpact, loan.Lender, LoanDefaultImpact);
                project.Record("loan-default", $"Loan default. Unpaid installment {due - payment:N0} C-Bills", loan.Lender);
                return;
            }
            loan.NextDue = CampaignCalendar.Add(project.Month, 1);
            loan.PaidTowardDue = 0;
        }

        internal static string RequisitionBlock(CampaignState state, CampaignAccounts ledger)
        {
            if (state.Career != CampaignCareer.Military) return "Faction requisitions require a military career.";
            if (state.Travel.HasValue) return "Finish traveling before using a requisition.";
            if (state.PendingActions.Length > 0) return "Resolve pending actions before requesting equipment.";
            if (ledger.Debt != 0) return "Clear Warchest Debt before requesting equipment.";
            return null;
        }

        internal IEnumerable<(int TableShift, int RowShift, string Variant, long Price, bool Adapted)> RequisitionOptions(CampaignState state)
        {
            var ledger = Read(state);
            if (RequisitionBlock(state, ledger) != null || ledger.RequisitionMonth != state.Month || ledger.RequisitionUsed) yield break;
            int shift = CampaignMilitary.Rank(state) >= 2 ? 1 : 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (int table in Rolls(ledger.TableDie, shift))
            foreach (int row in Rolls(ledger.RowDie, shift))
                if (data.Requisition(state, table, row, out var unit, out bool adapted) == null && seen.Add(unit) && EquipmentEpv(unit) is long epv)
                    yield return (table - ledger.TableDie, row - ledger.RowDie, unit, CampaignPricing.Purchase(epv), adapted);
        }

        private static IEnumerable<int> Rolls(int face, int shift)
        {
            yield return face;
            if (shift == 0) yield break;
            if (face > 1) yield return face - 1;
            if (face < 6) yield return face + 1;
        }

        private string RollRequisition(CampaignMonthContext project, CampaignState state, CampaignAccounts ledger)
        {
            if (RequisitionBlock(state, ledger) is string issue) return issue;
            if (ledger.RequisitionMonth == state.Month) return "The monthly requisition has already been rolled.";
            bool hasOption = Enumerable.Range(1, 6).Any(table =>
                Enumerable.Range(1, 6).Any(row => data.Requisition(state, table, row, out _, out _) == null));
            if (!hasOption) return "No published or approved era-legal requisition options are available.";
            ledger.RequisitionMonth = state.Month;
            ledger.TableDie = project.Roll("requisition-table", "Faction requisition subtable", 6);
            ledger.RowDie = project.Roll("requisition-row", "Faction requisition entry", 6);
            ledger.RequisitionUsed = false;
            return null;
        }

        internal string ContractProcurement(CampaignState state, string employer, int table, int row, out string variant, out bool adapted)
        {
            var buyer = state.Copy();
            buyer.AllegianceFactionId = employer;
            return data.Requisition(buyer, table, row, out variant, out adapted);
        }

        internal long? ContractPrice(string variant) => EquipmentEpv(variant) is long epv ? CampaignPricing.Purchase(epv) : null;

        internal string BuyContractEquipment(CampaignMonthContext project, CampaignState state, string key, string variant)
        {
            if (ContractPrice(variant) is not long price) return "Verified equipment PV is required.";
            if (state.Career == CampaignCareer.Military) price = checked(price + price / 2);
            if (price > project.ProjectedBalance) return "The treasury cannot cover that purchase.";
            project.Post("contract-purchase", "Contract purchase · " + data.UnitName(variant), -price, key);
            AddEquipment(project, state, LotId(state.Id, state.Month, key), variant);
            return null;
        }

        internal ICampaignMonthlyRule ClearServiceDebt() => new ServiceDebt();

        private sealed class ServiceDebt : ICampaignMonthlyRule
        {
            public string Id => "economy";
            public void Project(CampaignMonthContext project)
            {
                var ledger = Read(project.Snapshot());
                ledger.Debt = 0;
                ledger.DebtSince = ledger.PenalizedMonths = 0;
                ledger.Loan = null;
                ledger.Markets = Array.Empty<CampaignMarket>();
                ledger.RequisitionMonth = ledger.TableDie = ledger.RowDie = 0;
                ledger.RequisitionUsed = false;
                Save(project, ledger);
                project.Record("service-debt", "State paid outstanding debt on enlistment");
            }
        }

        private string Requisition(CampaignMonthContext project, CampaignState state, CampaignAccounts ledger, CampaignEconomyOrder order)
        {
            if (RequisitionBlock(state, ledger) is string issue) return issue;
            if (ledger.RequisitionMonth != state.Month || ledger.RequisitionUsed)
                return "A current, unused requisition roll is required.";
            int shift = CampaignMilitary.Rank(state) >= 2 ? 1 : 0;
            int table = ledger.TableDie + order.TableShift, row = ledger.RowDie + order.RowShift;
            if (order.TableShift < -shift || order.TableShift > shift || order.RowShift < -shift || order.RowShift > shift ||
                table is < 1 or > 6 || row is < 1 or > 6) return "This dice adjustment is unavailable at the current rank.";
            if (data.Requisition(state, table, row, out string variant, out bool adapted) is string error) return error;
            if (EquipmentEpv(variant) is not long epv) return "The requisition has no verified equipment PV.";
            long price = CampaignPricing.Purchase(epv);
            if (price > state.Treasury) return "The treasury cannot cover this requisition.";
            project.Post("requisition", adapted ? "Faction requisition · Era catalog fallback" : "Faction requisition · Published table", -price, variant);
            AddEquipment(project, state, LotId(state.Id, state.Month, "requisition"), variant);
            ledger.RequisitionUsed = true;
            if (order.TableShift != 0 || order.RowShift != 0)
                project.Record("requisition-adjustment", $"Requisition adjusted to {table} and {row}", variant);
            return null;
        }
    }
}
