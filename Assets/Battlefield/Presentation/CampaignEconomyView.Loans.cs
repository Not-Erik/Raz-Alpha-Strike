using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignEconomyView
    {
        private void DrawLoans(CampaignState state, CampaignAccounts ledger, RectTransform content)
        {
            var loan = ledger.Loan;
            var lender = loan?.Lender ?? economy.LocalLender(state);
            string name = lender == null ? "No verified local lender" : FactionName(lender, state.Month);
            var limit = CampaignPricing.LoanLimit(state.Scale);
            float row = 0;
            Heading(content, loan == null ? "Loan eligibility" : loan.Defaulted ? "In default" : "Outstanding loan", ref row);
            Line(content, $"{name} · Scale {state.Scale} · Principal limit {Money(limit)}", ref row);
            Line(content, $"General {state.GeneralReputation:+0;-0;0} · Affiliation {CampaignPricing.Standing(state, state.AllegianceFactionId):+0;-0;0}" +
                (lender == null ? "" : $" · Lender {CampaignPricing.Standing(state, lender):+0;-0;0}"), ref row);
            if (loan == null)
            {
                Line(content, $"Requires General and affiliated standing +{CampaignEconomy.RequiredLoanReputation} or higher, lender standing 0 or higher and no outstanding loan.", ref row);
                string issue = economy.LoanBlock(state);
                if (CampaignPersonnel.Read(state).Ended) issue = "The campaign has ended.";
                Line(content, issue ?? "Eligible to borrow.", ref row);
                if (issue == null)
                {
                    var input = AmountCommand(content, "Request loan", limit,
                        value => Transaction(new(CampaignEconomyAction.Borrow, amount: value)), ref row);
                    var approve = input.transform.parent.GetComponentInChildren<Button>();
                    var quote = Strip(content, row, 135);
                    row += 140;
                    input.onValueChanged.AddListener(Refresh);
                    Refresh(input.text);

                    void Refresh(string text)
                    {
                        ClearRows(quote);
                        float y = 0;
                        approve.interactable = long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long principal)
                            && principal > 0 && principal <= limit;
                        if (approve.interactable) LoanTerms(quote, CampaignEconomy.LoanTotal(principal), ref y);
                        else Line(quote, $"Enter a whole amount from 1 to {Money(limit)}.", ref y);
                    }
                }
            }
            else
            {
                LoanTerms(content, loan.Total, ref row);
                Line(content, $"Opened {CampaignWorkshop.MonthText(loan.Opened)} · Final due date {CampaignWorkshop.MonthText(loan.LastDue)}", ref row);
                AmountRow(content, "Outstanding balance", -loan.Balance, ref row);
                if (!loan.Defaulted)
                {
                    AmountRow(content, $"Next due · {CampaignWorkshop.MonthText(loan.NextDue)}", -CampaignEconomy.LoanDue(loan), ref row);
                    if (loan.PaidTowardDue > 0)
                        Line(content, $"Already paid toward next installment · {Money(loan.PaidTowardDue)}", ref row);
                }
                if (ledger.Debt > 0) Line(content, "Pay Warchest Debt in Finances before making a voluntary repayment.", ref row);
                else if (state.Treasury == 0) Line(content, "No cash is available for repayment.", ref row);
                else if (!CampaignPersonnel.Read(state).Ended)
                {
                    long available = Math.Min(state.Treasury, loan.Balance);
                    AmountCommand(content, "Repay loan", available,
                        value => Transaction(new(CampaignEconomyAction.Repay, amount: value)), ref row);
                    Line(content, $"Enter any whole amount up to {Money(available)}. Early payments reduce the next installment first.", ref row);
                }
            }

            Heading(content, "Repayment and default", ref row);
            Line(content, "Warchest Debt takes priority. Half of incoming funds goes to that debt until repaid. Loan installments require cash.", ref row);
            if (ledger.Debt > 0) Line(content, $"Current Warchest Debt · {Money(ledger.Debt)}", ref row);
            Line(content, $"Default reduces General and lender reputation by {-CampaignEconomy.LoanDefaultImpact} each, once. " +
                "The balance remains due. New loans stay blocked until repayment.", ref row);
            if (loan?.Defaulted == true) Line(content, "Automatic installments have stopped. Repay the outstanding balance manually.", ref row);
            content.sizeDelta = new Vector2(0, row + 4);
        }

        private static void LoanTerms(RectTransform parent, long total, ref float row)
        {
            long principal = CampaignEconomy.LoanPrincipal(total);
            AmountRow(parent, "Principal", principal, ref row);
            AmountRow(parent, "Interest · 20% once, rounded up", -(total - principal), ref row);
            AmountRow(parent, "Total repayment", -total, ref row);
            AmountRow(parent, $"Monthly installment · {CampaignEconomy.LoanMonths} months", -CampaignEconomy.LoanInstallment(total), ref row);
        }
    }
}
