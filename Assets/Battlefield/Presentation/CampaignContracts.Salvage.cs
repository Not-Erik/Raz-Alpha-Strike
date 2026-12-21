using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignSalvageLot
    {
        public Guid Id;
        public CampaignSalvageCandidate Item;
        public long Price;
        public bool Ransom, Claimed;
    }

    internal sealed partial class CampaignContracts
    {
        private bool ValidateSalvage(CampaignSalvageCandidate[] items, Guid[] deployment)
        {
            if (items == null) return true;
            var seen = new HashSet<(Team Side, int Slot)>();
            foreach (var item in items)
            {
                if (item == null || item.Side is not (Team.Allied or Team.Enemy) || item.Slot < 0 || !seen.Add((item.Side, item.Slot)) ||
                    item.Departure is not (MissionDeparture.None or MissionDeparture.Destroyed or MissionDeparture.Captured) ||
                    !Enum.IsDefined(typeof(TacticalLoss), item.Cause) || item.PrintedPv < 0 ||
                    string.IsNullOrWhiteSpace(item.Variant) || string.IsNullOrWhiteSpace(item.Name) ||
                    item.OwnedUnit.HasValue && (item.Side != Team.Allied || !deployment.Contains(item.OwnedUnit.Value)))
                    return false;
                if (workshop.Equipment(item.Variant, out var equipment) &&
                    (item.PrintedPv != equipment.Definition.Profile.Pv || equipment.Definition.Profile.IsInfantry ||
                    item.Condition.Armor < 0 || item.Condition.Armor > equipment.Definition.Profile.Armor ||
                    item.Condition.Structure < 0 || item.Condition.Structure > equipment.Definition.Profile.Structure ||
                    item.Condition.Engine < 0 || item.Condition.FireControl < 0 || item.Condition.Weapon < 0 ||
                    item.Condition.Movement < 0 || item.Condition.Motive < 0)) return false;
            }
            return true;
        }

        internal static long SalvageCredit(int printedPv, int rights)
        {
            int percentage = rights == -2 ? 25 : Math.Max(0, rights);
            return checked((long)printedPv * 20 * percentage / 100 * CampaignCalendarEngine.CbillsPerSupportPoint);
        }

        private void SettleSalvage(CampaignMonthContext project, CampaignState original, ContractLedger ledger, ContractTrack track,
            bool won, bool enemyWon, IReadOnlyList<WorkshopBattleDamage> equipment)
        {
            var contract = ledger.Active;
            int rights = ContractRules.Value(ContractTerm.Salvage, contract.Terms[(int)ContractTerm.Salvage]);
            var lots = new List<CampaignSalvageLot>();
            long printedPv = 0;
            var roster = project.Snapshot().Units.ToDictionary(unit => unit.Id);
            var assets = CampaignWorkshop.Read(project.Snapshot());
            foreach (var item in track.Salvage.OrderBy(item => item.Side).ThenBy(item => item.Slot))
            {
                if (item.PrintedPv <= 0 || !workshop.Equipment(item.Variant, out var entry) ||
                    entry.Definition.Profile.IsInfantry || economy.EquipmentEpv(item.Variant) is not long epv) continue;
                long price = CampaignPricing.Resale(epv);
                if (price <= 0) continue;
                if (item.Side == Team.Enemy)
                {
                    if (!won || rights == 0 || !Recovers(item, entry.Definition.Profile)) continue;
                    printedPv += item.PrintedPv;
                    if (rights != -2)
                    {
                        var id = CampaignEconomy.LotId(original.Id, track.Month, $"salvage/{track.Id}/{item.Slot}");
                        lots.Add(new CampaignSalvageLot { Id = id, Item = item, Price = price });
                    }
                }
                else if (enemyWon && item.OwnedUnit is Guid id && assets.Find(id) is { } condition &&
                    original.Units.Any(unit => unit.Id == id && unit.VariantId == item.Variant) &&
                    equipment.FirstOrDefault(row => row.UnitId == id) is { } battle &&
                    (!condition.Lost || battle.Captured && Recovers(item, entry.Definition.Profile)))
                {
                    // Workshop already rolled recovery for company losses. Keep the original identity and damage for ransom.
                    roster.Remove(id);
                    lots.Add(new CampaignSalvageLot { Id = id, Item = item, Price = price, Ransom = true });
                    project.Record($"salvage-lost/{item.Slot}", $"Left with the opposing force · {item.Name}", track.Id);
                }
            }
            track.SalvageLots = lots.ToArray();
            track.SalvageShare = SalvageCredit(checked((int)printedPv), rights);
            if (track.SalvageShare > 0)
                project.ApplyModule(economy.Receipt(track.SalvageShare, "Battlefield salvage share", track.Id));
            if (roster.Count != project.Snapshot().Units.Length)
            {
                project.SetRoster(roster.Values.OrderBy(unit => unit.Id).ToArray(), project.Snapshot().Pilots);
                project.ApplyModule(workshop.RecordSalvageLosses(track.Id, lots.Where(lot => lot.Ransom).Select(lot => lot.Id).ToArray()));
            }

            bool Recovers(CampaignSalvageCandidate item, UnitProfile profile)
            {
                if (item.Departure != MissionDeparture.Destroyed) return true;
                if (CampaignMaintenanceRules.CatastrophicLoss(profile, item.Cause == TacticalLoss.Crash, item.Cause == TacticalLoss.Ammunition))
                    return false;
                if (item.Cause is TacticalLoss.CriticalDestroyed or TacticalLoss.CrewKilled) return true;
                int? target = CampaignMaintenanceRules.RecoveryTarget(profile.Kind);
                var key = $"salvage/{item.Side}/{item.Slot}";
                return target.HasValue &&
                    project.Roll(key + "/a", $"Recovery for {item.Name} · first die", 6) +
                    project.Roll(key + "/b", $"Recovery for {item.Name} · second die", 6) >= target;
            }
        }

        internal ICampaignMonthlyRule ClaimSalvage(string contractId, string trackId, Guid id) =>
            Action((project, state, ledger) =>
            {
                var contract = FindContract(ledger, contractId);
                var track = contract?.Tracks.FirstOrDefault(row => row.Id == trackId);
                var lot = track?.SalvageLots.FirstOrDefault(row => row.Id == id);
                if (lot == null || lot.Claimed || contract.Outcome == ContractOutcome.Breach ||
                    state.Travel.HasValue || state.LocationSystemId != contract.Offer.System ||
                    Next(ledger.Active)?.Deployment != null || DebtRepairOnly(state) || state.Units.Any(unit => unit.Id == id) ||
                    (lot.Ransom && contract.Outcome == ContractOutcome.Open))
                    return "This recovery offer is unavailable.";
                if (state.Treasury < lot.Price) return "Insufficient cash to acquire this equipment.";
                if (!workshop.Equipment(lot.Item.Variant, out var item) || item.Definition.Profile.IsInfantry ||
                    economy.EquipmentEpv(lot.Item.Variant) is not long epv || CampaignPricing.Resale(epv) != lot.Price)
                    return "The equipment profile or valuation no longer matches the offer.";
                project.ApplyModule(workshop.AcquireSalvage(lot));
                project.Post($"salvage-buy/{id:N}", lot.Ransom ? "Equipment ransom" : "Salvage acquisition", -lot.Price, track.Id);
                lot.Claimed = true;
                return null;
            });

        internal long? SalvageRepairQuote(CampaignSalvageLot lot)
        {
            if (!workshop.Equipment(lot.Item.Variant, out var item) || item.Tons is not decimal tons || tons <= 0) return null;
            return CampaignMaintenanceRules.RepairCost(tons, lot.Ransom || lot.Item.Departure == MissionDeparture.Destroyed
                ? CampaignRepairLevel.RecoverableDestroyed : CampaignRepairLevel.Crippled,
                item.ClanOrMixed, item.Definition.Profile.IsVehicle);
        }
    }
}
