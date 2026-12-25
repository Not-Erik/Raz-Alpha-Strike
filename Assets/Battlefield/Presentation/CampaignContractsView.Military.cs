using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContractsView
    {
        private readonly HashSet<Guid> dischargeRoster = new();
        private bool autonomy;

        private void Military(RectTransform list, RectTransform content, CampaignState state, ContractLedger ledger)
        {
            var service = CampaignMilitary.Read(state);
            int rank = CampaignMilitary.Rank(state);
            Line(list, $"{CampaignMilitary.RankName(rank)} · {Faction(state.AllegianceFactionId)} · Serving since {CampaignWorkshop.MonthText(service.Since)}");
            Line(list, "Assignments use fixed service terms. Choose a parent command and a deployment roster.");
            if (service.Parent == null)
            {
                Line(content, "Select a parent command to receive orders.");
                foreach (var parent in CampaignMilitary.Parents(state))
                    Button(content, parent.Name, () => Review(rules.SetParentCommand(parent.Id)));
                return;
            }
            Line(list, CampaignMilitary.Parents(state).FirstOrDefault(row => row.Id == service.Parent).Name ?? "Assigned parent command");
            var terms = CampaignMilitary.Terms(rank, autonomy);
            Line(list, $"Scale {state.Scale} · {ContractRules.MonthlyPay(state.Scale, terms[0]):N0} C-Bills/month");
            foreach (var (step, index) in terms.Select((step, index) => (step, index)))
                if (index != 0) Line(list, Term((ContractTerm)index, step));
            if (rules.AssignmentBlock(state, ledger, out _, out _, out _) is string issue)
            {
                Line(content, issue);
                return;
            }
            Button(content, autonomy ? "Switch to salvage terms" : "Switch to greater autonomy", () => { autonomy = !autonomy; Draw(); });
            ResetSelection("military-orders", state.Scale);
            bool ready = Roster(content, state, null, state.Scale);
            Button(content, "Review orders", () =>
            {
                if (ready) Review(rules.RequestOrders(roster.ToArray(), autonomy));
            }).interactable = ready;
        }

        private void CareerActions(RectTransform content, CampaignState state)
        {
            var service = CampaignMilitary.Read(state);
            if (state.Career == CampaignCareer.Mercenary)
            {
                foreach (var unit in service.FormerUnits)
                    Button(content, "Review former equipment · " + economy.UnitName(unit.VariantId), () => Review(rules.RepurchaseFormer(unit.Id, false)));
                foreach (var pilot in service.FormerPilots)
                    Button(content, "Review former pilot · " + pilot.Name, () => Review(rules.RepurchaseFormer(pilot.Id, true)));
                return;
            }
            Line(content, $"Minimum service through {CampaignWorkshop.MonthText(CampaignCalendar.Add(service.Since, 12))}");
            if (state.Month >= CampaignCalendar.Add(service.Since, 12))
            {
                foreach (var unit in state.Units)
                    Button(content, $"{(dischargeRoster.Contains(unit.Id) ? "✓ " : "")}{economy.UnitName(unit.VariantId)}",
                        () => { if (!dischargeRoster.Add(unit.Id)) dischargeRoster.Remove(unit.Id); Draw(); });
                Button(content, "Review lawful discharge · registered hiring hall required",
                    () => Review(rules.LeaveService(dischargeRoster.ToArray(), rogue: false)));
            }
            Button(content, "Review going rogue · −3 reputation and employer ban",
                () => Review(rules.LeaveService(Array.Empty<Guid>(), rogue: true)));
        }
    }
}
