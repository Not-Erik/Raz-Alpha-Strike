using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContracts
    {
        internal ICampaignMonthlyRule Accept(string id, int scale, int[] proposed, Guid[] roster) =>
            Action((project, state, ledger) =>
            {
                var offer = ledger.Offers.FirstOrDefault(row => row.Id == id);
                if (offer == null || ledger.Active != null || state.Travel.HasValue || state.Career != CampaignCareer.Mercenary ||
                    CampaignPersonnel.Read(state).Ended || ledger.OfferMonth != state.Month || ledger.OfferSystem != state.LocationSystemId ||
                    CampaignPricing.Standing(state, offer.Employer) <= -10 || CampaignMilitary.Banned(state, offer.Employer))
                    return "This contract offer is unavailable.";
                if (ContractRules.NegotiationBlock(offer.Terms, proposed, scale, state.GeneralReputation) is string issue) return issue;
                if (!catalog.CanTravel(state, offer.System)) return "There is no current route to the contract system.";
                if (RosterBlock(state, roster, scale, true, null, out int ownedPv, out _) is string blocked) return blocked;
                if (scale > state.Scale && ownedPv < scale * 100) return "A higher contract Scale requires its full Track PV in the signing roster.";
                var total = ContractRules.TrackCount(offer.Kind, Two(project, "intensity"));
                var schedule = ContractRules.Schedule(ContractRules.Duration(offer.Kind), total,
                    project.Roll("timing", "Contract intensity timing", 6));
                ledger.Active = new CampaignContract
                {
                    Offer = offer, Scale = scale, Terms = (int[])proposed.Clone(), Roster = roster.OrderBy(x => x).ToArray(), Schedule = schedule
                };
                ledger.Offers = Array.Empty<ContractOffer>();
                project.SetScale(scale);
                project.Record("signed", "Signed " + offer.Focus + " contract", id);
                if (state.LocationSystemId == offer.System) OpenMonth(project, ledger, receipt: true);
                return null;
            });

        internal string RosterBlock(CampaignState state, Guid[] roster, int scale, bool contract, CampaignContract agreement,
            out int pv, out int capacity, IReadOnlyList<BarracksDetachment> detachments = null)
        {
            pv = capacity = 0;
            if (scale is < 1 or > 3 || roster == null || roster.Length == 0 || roster.Distinct().Count() != roster.Length)
                return "Select distinct equipment for a supported Scale.";
            var limits = ForceScaleDefinition.For((ForceScale)scale).Value;
            var career = CampaignPersonnel.Read(state);
            var pilots = state.Pilots.ToDictionary(pilot => pilot.Id);
            foreach (var id in roster)
            {
                var unit = state.Units.FirstOrDefault(u => u.Id == id);
                var crew = unit.PilotId is Guid pilot ? career.Find(pilot) : null;
                bool hired = crew?.Temporary == true;
                if (unit.Id == Guid.Empty || hired && (contract || crew.HireContract != agreement?.Offer.Id) ||
                    agreement != null && !agreement.Roster.Contains(id) && !hired &&
                        detachments?.Any(group => group.Unit == id && agreement.Roster.Contains(group.Barracks)) != true ||
                    !catalog.TryUnit(state, unit, !contract, out var definition))
                    return "The selection contains unavailable or unassigned equipment.";
                int skill = unit.PilotId is Guid pilotId && pilots.TryGetValue(pilotId, out var person) ? person.Skill : 4;
                if (definition.Profile.IsInfantry)
                    skill = CampaignWorkshop.BarracksSkill(state, detachments?.FirstOrDefault(group => group.Unit == id)?.Barracks ?? id, skill);
                pv += checked((int)CombatPointValue.Adjust(definition.Profile.Pv, skill));
                capacity += ForceScaleDefinition.UnitCapacity(definition.Profile);
            }
            if (pv > (contract ? limits.ContractPv : limits.TrackPv) || capacity > limits.CapacityHalfUnits)
                return "The selection exceeds Combat PV or weighted capacity.";
            return null;
        }

        internal ICampaignMonthlyRule BeginDuty() => Action((project, state, ledger) =>
        {
            if (ledger.Active is not { StartMonth: 0 } contract || state.Travel.HasValue || state.LocationSystemId != contract.Offer.System)
                return "The company has not arrived for a new contract.";
            OpenMonth(project, ledger, receipt: true);
            return null;
        });

        private void OpenMonth(CampaignMonthContext project, ContractLedger ledger, bool receipt)
        {
            var contract = ledger.Active;
            if (contract.StartMonth == 0) contract.StartMonth = project.Month;
            int index = contract.PaidMonths++;
            long amount = ContractRules.MonthlyPay(contract.Scale, contract.Terms[0]);
            if (receipt)
            {
                project.Post("base-pay", "Contract monthly base pay", amount, contract.Offer.Id);
                project.ApplyModule(economy.RepayReceiptDebt(amount));
            }
            else project.Post("base-pay", "Contract monthly base pay", amount, contract.Offer.Id);
            for (int i = 0; i < contract.Schedule[index]; i++)
            {
                string id = $"{contract.Offer.Id}-{index + 1}-{i + 1}";
                var mission = ContractRules.Mission(contract.Offer.Kind, project.Roll(id + "/mission", "Contract mission", 6));
                var track = new ContractTrack
                {
                    Id = id, Mission = mission, Scale = contract.Scale, Month = project.Month,
                    Seed = project.Roll(id + "/seed", "Tactical battle seed", int.MaxValue),
                    Attacker = ContractRules.Attacker(contract.Offer.Kind, mission, project.Roll(id + "/side", "Mission role", 6))
                };
                contract.Tracks = contract.Tracks.Append(track).ToArray();
                project.QueueAction(new CampaignPendingAction { Id = id, Label = "Contract track · " + mission, RelatedId = contract.Offer.Id });
            }
        }

        private void PayTravelMonth(CampaignMonthContext project, CampaignContract contract, bool receipt)
        {
            contract.TravelPayMonths++;
            long amount = ContractRules.MonthlyPay(contract.Scale, contract.Terms[0]) *
                ContractRules.Value(ContractTerm.Transport, contract.Terms[1]) / 100;
            if (amount == 0) return;
            project.Post("travel-month", "Employer travel-month pay", amount, contract.Offer.Id);
            if (receipt) project.ApplyModule(economy.RepayReceiptDebt(amount));
        }

        internal static CampaignContract FareAgreement(CampaignState state, string destination) =>
            Read(state) is var ledger && ledger.Active is { } active ? (active.Offer.System == destination ? active : null) :
                ledger.Archive.LastOrDefault(contract => CanReturn(state, contract) && contract.Offer.Origin == destination);

        internal static bool CanReturn(CampaignState state, CampaignContract contract) =>
            contract != null && !contract.ReturnUsed && (contract.Outcome is ContractOutcome.Success or ContractOutcome.Failure) &&
            contract.Offer.Origin != null && state.LocationSystemId == contract.Offer.System &&
            state.LocationSystemId != contract.Offer.Origin && !state.Travel.HasValue;

        internal ICampaignMonthlyRule NoteFare(string id, long gross) => Action((project, state, ledger) =>
        {
            var contract = ledger.Active?.Offer.Id == id ? ledger.Active : ledger.Archive.FirstOrDefault(row => row.Offer.Id == id);
            if (contract == null) return "The contract transport terms changed.";
            if (contract == ledger.Active)
            {
                int jumps = (int)(gross / (500_000L * contract.Scale) - 1);
                if (jumps >= 4 && contract.TravelPayMonths < contract.Schedule.Length / 3)
                    PayTravelMonth(project, contract, receipt: true);
            }
            else contract.ReturnUsed = true;
            return null;
        });

        internal ICampaignMonthlyRule End(bool emergency) => Action((project, state, ledger) =>
        {
            var contract = ledger.Active;
            if (contract == null || state.Travel.HasValue || Next(contract)?.Deployment != null)
                return "No unlocked contract can be terminated.";
            if (emergency && !CanTerminateEmergency(state, contract.Scale))
                return "Emergency termination requires surviving eligible Combat PV below two-thirds of the Scale limit.";
            Archive(project, ledger, emergency ? ContractOutcome.EmergencyTermination : ContractOutcome.Breach);
            return null;
        });

        private bool CanTerminateEmergency(CampaignState state, int scale)
        {
            int pv = 0;
            var career = CampaignPersonnel.Read(state);
            foreach (var unit in state.Units)
            {
                if (unit.PilotId is Guid pilot && career.Find(pilot) is { Temporary: true } ||
                    CampaignWorkshop.TrackCondition(state, unit.Id)?.Damage >= CampaignRepairLevel.RecoverableDestroyed ||
                    !catalog.TryUnit(state, unit, false, out var definition)) continue;
                int skill = unit.PilotId is Guid id ? state.Pilots.FirstOrDefault(p => p.Id == id).Skill : 4;
                pv += checked((int)CombatPointValue.Adjust(definition.Profile.Pv, skill));
            }
            return pv * 3 < scale * 200;
        }

        private static void Complete(CampaignMonthContext project, ContractLedger ledger)
        {
            var contract = ledger.Active;
            if (Next(contract) != null) return;
            int success = contract.Tracks.Count(t => t.Outcome == TrackOutcome.Success);
            var outcome = success * 2 > contract.Tracks.Length || contract.Tracks.Length == 0 &&
                contract.Offer.Kind == ContractKind.Garrison ? ContractOutcome.Success : ContractOutcome.Failure;
            Archive(project, ledger, outcome);
        }

        private static void Archive(CampaignMonthContext project, ContractLedger ledger, ContractOutcome outcome)
        {
            var contract = ledger.Active;
            contract.Outcome = outcome;
            int standing = outcome switch
            {
                ContractOutcome.Success => 1, ContractOutcome.EmergencyTermination => -1, ContractOutcome.Breach => -3, _ => 0
            };
            project.ChangeReputation(standing, contract.Offer.Employer, standing);
            if (outcome == ContractOutcome.Success) project.ChangeReputation(0, contract.Offer.Enemy, -1);
            foreach (var track in contract.Tracks.Where(track => track.Outcome == TrackOutcome.Pending))
                project.ResolveAction(track.Id);
            ledger.Active = null;
            ledger.Archive = ledger.Archive.Append(contract).ToArray();
            project.Record("closed", "Contract outcome · " + outcome, contract.Offer.Id);
        }

        internal ICampaignMonthlyRule SkipInDebt() => Action((project, state, ledger) =>
        {
            var account = CampaignEconomy.Read(state);
            var contract = ledger.Active;
            var track = Next(contract);
            if (account.Debt == 0 || ledger.SkippedDebtEpisode == account.DebtEpisode || track == null || track.Deployment != null)
                return "A single unlocked track can be skipped during a Warchest Debt episode.";
            ledger.SkippedDebtEpisode = account.DebtEpisode;
            contract.CommandDowngrade = true;
            track.Outcome = TrackOutcome.DebtSkip;
            project.ResolveAction(track.Id);
            project.Record("skipped", "Track skipped under Warchest Debt · next command rights reduced", track.Id);
            return null;
        });
    }
}
