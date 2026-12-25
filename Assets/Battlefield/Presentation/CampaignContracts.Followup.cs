using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContracts
    {
        private static CampaignContract FindContract(ContractLedger ledger, string id) =>
            ledger.Active?.Offer.Id == id ? ledger.Active : ledger.Archive.FirstOrDefault(row => row.Offer.Id == id);

        internal IEnumerable<CampaignUnit> HireReplacements(CampaignState state, CampaignHireLiability liability)
        {
            if (liability.Replacement.HasValue || state.Travel.HasValue) yield break;
            var assets = CampaignWorkshop.Read(state);
            var accounts = CampaignEconomy.Read(state);
            var hires = CampaignPersonnel.Read(state).Records.Where(record => record.Temporary && record.HireUnit.HasValue)
                .Select(record => record.HireUnit.Value).ToHashSet();
            foreach (var unit in state.Units)
            {
                if (unit.PilotId.HasValue || Reserved(state, unit.Id) || DeploymentLocked(state, unit.Id) ||
                    accounts.DamagedEquipment.Contains(unit.Id) || hires.Contains(unit.Id) ||
                    !catalog.TryUnit(state, unit, false, out var definition)) continue;
                var condition = CampaignWorkshop.Unit(state, assets, unit);
                if (condition.Job == null && condition.Damage == CampaignRepairLevel.Fit &&
                    (definition.Profile.Kind == liability.Kind ||
                    definition.Profile.IsMech && liability.Kind is UnitKind.BattleMech or UnitKind.IndustrialMech))
                    yield return unit;
            }
        }

        internal ICampaignMonthlyRule ReplaceHire(string contractId, string trackId, Guid lost, Guid replacement) =>
            Action((project, state, ledger) =>
            {
                var track = FindContract(ledger, contractId)?.Tracks.FirstOrDefault(row => row.Id == trackId);
                var liability = track?.HireLiabilities.FirstOrDefault(row => row.LostUnit == lost);
                if (liability == null || !HireReplacements(state, liability).Any(row => row.Id == replacement))
                    return "Select an available, fully repaired same-type replacement from unassigned reserves.";
                liability.Replacement = replacement;
                project.SetRoster(state.Units.Where(row => row.Id != replacement).ToArray(), state.Pilots);
                project.Record("hire-replacement", "Transferred same-type replacement to the temporary hire", lost.ToString("N"));
                return null;
            });

        internal static bool ProcurementOpen(CampaignState state, CampaignContract contract, ContractTrack track) =>
            !state.Travel.HasValue && contract.Offer.System == state.LocationSystemId &&
            CampaignEconomy.Read(state).Debt == 0 && !DebtRepairOnly(state) && CampaignPricing.Standing(state, contract.Offer.Employer) > CampaignPricing.ClosedStanding &&
            state.PendingActions.All(action => action.RelatedId == contract.Offer.Id) &&
            contract.Outcome != ContractOutcome.Breach && (track.Outcome is TrackOutcome.Success or TrackOutcome.Failure) &&
            track.Month == state.Month && contract.Tracks.LastOrDefault(row => row.Outcome is TrackOutcome.Success or TrackOutcome.Failure) == track &&
            Next(contract)?.Deployment == null;

        private string ProcurementCandidate(CampaignState state, CampaignContract contract, int table, int row, out bool adapted)
        {
            if (economy.ContractProcurement(state, contract.Offer.Employer, table, row, out string variant, out adapted) != null ||
                string.IsNullOrEmpty(variant) || !catalog.TryUnit(state, new CampaignUnit { VariantId = variant }, false, out var profile) ||
                !profile.Profile.IsMech || economy.ContractPrice(variant) == null) return null;
            return variant;
        }

        internal ICampaignMonthlyRule RollProcurement(string contractId, string trackId) =>
            Action((project, state, ledger) =>
            {
                var contract = FindContract(ledger, contractId);
                var track = contract?.Tracks.FirstOrDefault(row => row.Id == trackId);
                if (track == null || !ProcurementOpen(state, contract, track) || track.Procurement != null)
                    return "No unused post-track purchase window is available.";
                if (!Enumerable.Range(1, 6).Any(table => Enumerable.Range(1, 6).Any(row =>
                    ProcurementCandidate(state, contract, table, row, out _) != null)))
                    return "No eligible BattleMechs are available on the employer purchase table or era-legal fallback.";

                track.Procurement = new ContractProcurement[track.ProcurementRolls];
                for (int index = 0; index < track.Procurement.Length; index++)
                {
                    int table = project.Roll("purchase-table/" + index, "Employer purchase subtable", 6);
                    int row = project.Roll("purchase-row/" + index, "Employer purchase entry", 6);
                    string variant = ProcurementCandidate(state, contract, table, row, out bool adapted);
                    track.Procurement[index] = new ContractProcurement { Table = table, Row = row, Variant = variant, Adapted = adapted };
                    project.Record("purchase-option/" + index, variant == null ? "No eligible result" : economy.UnitName(variant), track.Id);
                }
                return null;
            });

        internal ICampaignMonthlyRule BuyProcurement(string contractId, string trackId, int slot) =>
            Action((project, state, ledger) =>
            {
                var contract = FindContract(ledger, contractId);
                var track = contract?.Tracks.FirstOrDefault(row => row.Id == trackId);
                if (track == null || !ProcurementOpen(state, contract, track) || track.Procurement == null ||
                    (uint)slot >= track.Procurement.Length || track.Procurement[slot] is not { Purchased: false, Variant: not null } entry)
                    return "This employer purchase option is unavailable.";
                if (ProcurementCandidate(state, contract, entry.Table, entry.Row, out _) != entry.Variant)
                    return "The employer purchase option no longer matches the eligible catalog.";
                if (economy.BuyContractEquipment(project, state, track.Id + "/purchase/" + slot, entry.Variant) is string issue) return issue;
                entry.Purchased = true;
                return null;
            });

        internal long? ProcurementPrice(CampaignState state, string variant) => economy.ContractPrice(variant) is long price
            ? state.Career == CampaignCareer.Military ? checked(price + price / 2) : price : null;

        internal ICampaignMonthlyRule RepairHire(Guid id) => workshop.Repair(id);
        internal ICampaignMonthlyRule TreatHire(Guid pilot, string track) => personnel.HealBetweenTracks(pilot, track);
        internal ICampaignMonthlyRule PlanHireRecovery(Guid pilot) => personnel.ChangeRecovery(pilot);
    }
}
