using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignWorkshop
    {
        internal long? RepairQuote(WorkshopEquipment equipment, CampaignRepairLevel damage, CampaignState state = null) =>
            equipment.Tons is decimal tons && damage is > CampaignRepairLevel.Fit and < CampaignRepairLevel.Lost ?
                CampaignMaintenanceRules.RepairCost(tons, damage, equipment.ClanOrMixed,
                    equipment.Definition.Profile.IsVehicle || equipment.Definition.Profile.Kind == UnitKind.BattleArmor) * ServicePercent(state) / 100 : null;

        private int ServicePercent(CampaignState state) => state == null ? 100 : economy?.Contracts?.WorkshopPercent(state) ?? 100;

        internal ICampaignMonthlyRule Repair(Guid id) => UnitAction(id, (project, state, data, unit, condition, equipment) =>
        {
            if (RepairQuote(equipment, condition.Damage, state) is not long price)
                return condition.Damage == CampaignRepairLevel.Fit ? "There is no verified reparable damage." : "Verified tonnage is required.";
            if (price > project.ProjectedBalance) return "The treasury cannot cover that repair.";
            bool immediate = CampaignMaintenanceRules.ImmediateRepair(condition.Damage, equipment.Omni);
            project.Post("repair", "Repair · " + equipment.Name, -price, id.ToString("N"));
            Expense(data, project, condition.UnitId, WorkshopExpenseKind.Repair, price, condition.DamageContract, condition.DamageTrack);
            if (immediate) condition.Restore();
            else StartJob(project, condition, "Repair · " + equipment.Name);
            condition.DamageContract = condition.DamageTrack = null;
            return null;
        });

        private const long AlternateReloadCost = 100 * CampaignCalendarEngine.CbillsPerSupportPoint;

        internal long RearmQuote(WorkshopUnit condition, WorkshopEquipment equipment, SpecialMunitions weapon, ArtilleryAmmo artillery,
            CampaignState state = null) =>
            ((!condition.StandardLoaded && !equipment.Definition.Profile.HasAbility("ENE") ? CampaignMaintenanceRules.StandardReloadCost : 0) +
            (weapon != SpecialMunitions.None && (weapon != condition.WeaponAmmo || !condition.WeaponLoaded) ? AlternateReloadCost : 0) +
            (artillery != ArtilleryAmmo.Standard && (artillery != condition.ArtilleryAmmo || !condition.ArtilleryLoaded) ? AlternateReloadCost : 0)) * ServicePercent(state) / 100;

        internal ICampaignMonthlyRule Rearm(Guid id, SpecialMunitions weapon, ArtilleryAmmo artillery) =>
            UnitAction(id, (project, state, data, unit, condition, equipment) =>
            {
                if (CampaignContracts.DebtRepairOnly(state) || CampaignContracts.RearmBlocked(state))
                    return "Contract restrictions prevent rearming during this repair interval.";
                if (condition.Destroyed) return "Recover the unit before loading ammunition.";
                if (!Enum.IsDefined(typeof(SpecialMunitions), weapon) || !Enum.IsDefined(typeof(ArtilleryAmmo), artillery))
                    return "Choose valid ammunition types.";
                if (ArmyDraft.LoadoutBlock(equipment.Definition, weapon, artillery) is string invalid) return invalid;
                long price = RearmQuote(condition, equipment, weapon, artillery, state);
                if (price > project.ProjectedBalance) return "The treasury cannot cover that ammunition load.";
                if (price == 0 && weapon == condition.WeaponAmmo && artillery == condition.ArtilleryAmmo && condition.StandardLoaded)
                    return "This ammunition load is already ready.";
                if (price > 0)
                {
                    project.Post("rearm", "Rearm · " + equipment.Name, -price, id.ToString("N"));
                    long eligible = RearmQuote(condition, equipment, weapon == condition.WeaponAmmo ? weapon : SpecialMunitions.None,
                        artillery == condition.ArtilleryAmmo ? artillery : ArtilleryAmmo.Standard, state);
                    Expense(data, project, condition.UnitId, WorkshopExpenseKind.Rearm, eligible, condition.AmmoContract, condition.AmmoTrack);
                }
                else project.Record("load", "Ammunition selection changed · " + equipment.Name, id.ToString("N"));
                condition.StandardLoaded = condition.WeaponLoaded = condition.ArtilleryLoaded = true;
                condition.AmmoContract = condition.AmmoTrack = null;
                condition.WeaponAmmo = weapon;
                condition.ArtilleryAmmo = artillery;
                return null;
            });

        internal (long Price, bool Omni)? RefitQuote(WorkshopEquipment source, WorkshopEquipment target, CampaignState state = null)
        {
            if (source.Chassis == null || source.Chassis != target.Chassis || source.Definition.Id == target.Definition.Id) return null;
            bool omni = source.Omni && target.Omni;
            if (omni) return source.Tons is decimal tons ? (CampaignMaintenanceRules.OmniCost(tons) * ServicePercent(state) / 100, true) : null;
            if (source.Definition.Profile.Pv <= 0 || target.Definition.Profile.Pv <= 0) return null;
            long current = CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(source.Definition.Profile.Pv));
            long next = CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(target.Definition.Profile.Pv));
            return ((current + 3) / 4 + Math.Max(0, next - current), false);
        }

        internal string RefitBlock(CampaignState state, CampaignUnit unit, WorkshopEquipment equipment,
            string targetId, bool omni, bool contractFacility = false, string contractFaction = null)
        {
            if (!catalog.RefitEligible(state, targetId, contractFaction))
                return "The target variant is outside verified historical availability.";
            if (!catalog.PilotCompatible(state, unit, targetId))
                return "The assigned pilot or abilities are incompatible with that configuration.";
            if (!omni && !contractFacility && !catalog.Facility(state, equipment))
                return "Conventional refits require a verified suitable facility.";
            return null;
        }

        internal ICampaignMonthlyRule Refit(Guid id, string targetId, bool contractFacility = false, string contractFaction = null) =>
            UnitAction(id, (project, state, _, unit, condition, equipment) =>
            {
                if (condition.Damage != CampaignRepairLevel.Fit || CampaignEconomy.Read(state).DamagedEquipment.Contains(id))
                    return "Fully repair the unit before reconfiguration or refit.";
                if (CampaignContracts.DebtRepairOnly(state)) return "Only repairs are available during this Warchest Debt interval.";
                if (!catalog.TryEquipment(targetId, out var target) || RefitQuote(equipment, target, state) is not { } quote)
                    return "A different, verified variant of the same chassis is required.";
                if (RefitBlock(state, unit, equipment, targetId, quote.Omni, contractFacility, contractFaction) is string issue)
                    return issue;
                if (quote.Price > project.ProjectedBalance) return "The treasury cannot cover this refit.";
                project.Post("refit", (quote.Omni ? "Omni configuration · " : "Conventional refit · ") + target.Name,
                    -quote.Price, id.ToString("N"));
                if (quote.Omni)
                {
                    unit.VariantId = targetId;
                    condition.Variant = targetId;
                    project.SetRoster(state.Units.Select(row => row.Id == id ? unit : row).ToArray(), state.Pilots);
                    ResetForRefit(condition, target.Definition);
                }
                else StartJob(project, condition, "Refit · " + target.Name, targetId);
                return null;
            });

        private static void Expense(WorkshopLedger data, CampaignMonthContext project, Guid unit,
            WorkshopExpenseKind kind, long amount, string contract, string track)
        {
            if (amount == 0 || string.IsNullOrWhiteSpace(contract) || string.IsNullOrWhiteSpace(track)) return;
            var snapshot = project.Snapshot();
            string id = $"{snapshot.Revision}/{unit:N}/{kind}";
            data.Expenses = data.Expenses.Append(new WorkshopExpense
            {
                Id = id, Contract = contract, Track = track, Kind = kind, BaseAmount = amount,
                SupportPenalty = kind == WorkshopExpenseKind.Loss ? 0 : CampaignContracts.SupportPenalty(snapshot, contract)
            }).ToArray();
        }

        internal static ICampaignMonthlyRule Treatment(Guid pilot, string contract, string track, long amount) =>
            new TreatmentExpense(pilot, contract, track, amount);

        private sealed class TreatmentExpense : ICampaignMonthlyRule
        {
            private readonly Guid pilot;
            private readonly string contract, track;
            private readonly long amount;
            public string Id => "assets";
            internal TreatmentExpense(Guid pilot, string contract, string track, long amount) =>
                (this.pilot, this.contract, this.track, this.amount) = (pilot, contract, track, amount);
            public void Project(CampaignMonthContext project)
            {
                var ledger = Read(project.Snapshot());
                Expense(ledger, project, pilot, WorkshopExpenseKind.Treatment, amount, contract, track);
                Save(project, ledger);
            }
        }

        // An authoritative contract adapter passes approved coverage and the expense's owning contract.
        internal ICampaignMonthlyRule Reimburse(string contract, string expenseId, WorkshopSupport support, int percentage) =>
            Action((project, _, data) =>
            {
                var expense = data.Expenses.FirstOrDefault(row => row.Id == expenseId && row.Contract == contract);
                if (expense == null || expense.Settled || percentage is < 0 or > 100 || !Enum.IsDefined(typeof(WorkshopSupport), support))
                    return "This contract expense or support rate is unavailable.";
                if (expense.Kind == WorkshopExpenseKind.Loss && support != WorkshopSupport.Battle)
                    return "Straight support does not cover permanent loss.";
                long credit = (long)decimal.Floor(expense.BaseAmount * (support == WorkshopSupport.Battle && expense.Kind != WorkshopExpenseKind.Loss ? 100 : percentage) / 100m);
                if (credit > 0)
                {
                    if (economy == null) return "Reimbursement requires a campaign economy.";
                    project.ApplyModule(economy.Receipt(credit, "Employer Workshop reimbursement", expenseId));
                }
                expense.Settled = true;
                expense.Reimbursed = credit;
                project.Record("reimbursed/" + expenseId, "Recorded employer reimbursement", expenseId);
                return null;
            }, settlement: true);

        internal ICampaignMonthlyRule RecordSalvageLosses(string track, Guid[] lots) => Action((project, state, data) =>
        {
            foreach (var id in lots)
            {
                if (data.Find(id) is not { } row || !data.SettledTracks.Contains(track, StringComparer.Ordinal))
                    return "The ransom equipment does not match the settled track.";
                row.Lost = true;
            }
            return null;
        }, settlement: true);

        internal ICampaignMonthlyRule AcquireSalvage(CampaignSalvageLot lot) => Action((project, state, data) =>
        {
            if (data.Find(lot.Id) is { } prior && (!lot.Ransom || !prior.Lost)) return "This equipment is already registered.";
            var damage = lot.Item.Condition;
            var row = new WorkshopUnit
            {
                UnitId = lot.Id, Variant = lot.Item.Variant, Tactical = damage, Armor = damage.Armor, Structure = damage.Structure,
                Engine = damage.Engine, FireControl = damage.FireControl, Movement = damage.Movement, Weapon = damage.Weapon,
                Motive = damage.Motive, Destroyed = lot.Ransom || lot.Item.Departure == MissionDeparture.Destroyed,
                Crippled = !lot.Ransom && lot.Item.Departure != MissionDeparture.Destroyed,
                StandardLoaded = false
            };
            Put(data, row);
            project.SetRoster(state.Units.Append(new CampaignUnit { Id = lot.Id, VariantId = lot.Item.Variant }).ToArray(), state.Pilots);
            return null;
        }, settlement: true);

        internal ICampaignMonthlyRule ClearDetachments(HashSet<Guid> detachments, HashSet<Guid> lostBarracks, HashSet<Guid> penalized) =>
            Action((project, state, data) =>
            {
                data.Units = data.Units.Where(row => !detachments.Contains(row.UnitId)).ToArray();
                foreach (var row in data.Units.Where(row => lostBarracks.Contains(row.UnitId))) row.Lost = true;
                foreach (var row in data.Units.Where(row => penalized.Contains(row.UnitId)))
                    row.BarracksSkillPenalty = Math.Min(7, row.BarracksSkillPenalty + 1);
                return null;
            }, settlement: true);

        // One finalized tactical result per track, applied after personnel resolution while the roster still owns its equipment.
        internal ICampaignMonthlyRule RecordTrack(string track, string contract, IReadOnlyList<WorkshopBattleDamage> results) =>
            Action((project, state, data) =>
            {
                if (string.IsNullOrWhiteSpace(track) || results == null || data.SettledTracks.Contains(track, StringComparer.Ordinal) ||
                    results.Any(row => row == null) || results.Select(row => row.UnitId).Distinct().Count() != results.Count)
                    return "Invalid or already recorded Workshop battle result.";
                var units = state.Units.ToDictionary(unit => unit.Id);
                foreach (var damage in results.OrderBy(row => row.UnitId))
                {
                    if (!units.TryGetValue(damage.UnitId, out var unit) || !catalog.TryEquipment(unit.VariantId, out var equipment))
                        return "Battle damage refers to unavailable owned equipment.";
                    var row = Unit(state, data, unit);
                    var profile = equipment.Definition.Profile;
                    if (row.Job != null || row.Destroyed || row.Lost || damage.Armor < (damage.Tactical.HasValue ? 0 : row.Armor) || damage.Structure < row.Structure ||
                        damage.Armor > profile.Armor || damage.Structure > profile.Structure || damage.Engine < row.Engine ||
                        damage.FireControl < row.FireControl || damage.Movement < row.Movement || damage.Weapon < row.Weapon || damage.Motive < row.Motive ||
                        !damage.Destroyed && (damage.Crash || damage.AmmoOrFuel || damage.AutomaticRecovery ||
                        profile.Structure > 0 && damage.Structure == profile.Structure))
                        return "Battle result carries an invalid condition or an unavailable unit.";
                    string id = unit.Id.ToString("N");
                    bool priorDamage = row.Damage != CampaignRepairLevel.Fit;
                    bool priorSupply = !row.StandardLoaded || !row.WeaponLoaded || !row.ArtilleryLoaded;
                    bool newDamage = damage.Armor > row.Armor || damage.Structure > row.Structure || damage.Engine > row.Engine ||
                        damage.FireControl > row.FireControl || damage.Movement > row.Movement || damage.Weapon > row.Weapon || damage.Motive > row.Motive ||
                        damage.Crippled && !row.Crippled || damage.Destroyed;
                    if (newDamage)
                    {
                        row.DamageContract = !priorDamage || row.DamageContract == contract ? contract : null;
                        row.DamageTrack = row.DamageContract == null ? null : track;
                    }
                    (row.Armor, row.Structure, row.Engine, row.FireControl, row.Movement, row.Weapon, row.Motive, row.Crippled, row.Destroyed) =
                        (damage.Armor, damage.Structure, damage.Engine, damage.FireControl, damage.Movement, damage.Weapon, damage.Motive,
                            damage.Crippled || row.Crippled, damage.Destroyed);
                    if (damage.Participated)
                    {
                        row.AmmoContract = !priorSupply || row.AmmoContract == contract ? contract : null;
                        row.AmmoTrack = row.AmmoContract == null ? null : track;
                        row.StandardLoaded = profile.HasAbility("ENE");
                        row.WeaponLoaded = row.WeaponAmmo == SpecialMunitions.None;
                        row.ArtilleryLoaded = row.ArtilleryAmmo == ArtilleryAmmo.Standard;
                    }
                    if (damage.Participated && damage.Tactical.HasValue) row.Tactical = damage.Tactical;
                    if (damage.Captured)
                    {
                        row.Lost = true;
                        units.Remove(unit.Id);
                        project.Record("captured/" + id, "Equipment captured · " + equipment.Name, track);
                    }
                    else if (damage.Destroyed && profile.IsInfantry)
                    {
                        row.Restore();
                        row.DamageTrack = row.DamageContract = null;
                        project.Record("barracks/" + id, "Destroyed detachment replenished from barracks", track);
                    }
                    else if (damage.Destroyed)
                    {
                        row.Lost = CampaignMaintenanceRules.CatastrophicLoss(profile, damage.Crash, damage.AmmoOrFuel);
                        if (!row.Lost && !damage.AutomaticRecovery)
                        {
                            int? target = CampaignMaintenanceRules.RecoveryTarget(profile.Kind);
                            row.Lost = !target.HasValue || project.Roll("recovery-a/" + id, "Equipment recovery die 1", 6) +
                                project.Roll("recovery-b/" + id, "Equipment recovery die 2", 6) < target;
                        }
                        if (row.Lost)
                        {
                            units.Remove(unit.Id);
                            if (profile.Pv > 0) Expense(data, project, row.UnitId, WorkshopExpenseKind.Loss,
                                CampaignPricing.Purchase(CampaignPricing.EquipmentEpv(profile.Pv)), contract, track);
                        }
                    }
                    Put(data, row);
                    project.Record("damage/" + id, $"{equipment.Name} · {row.Damage}" +
                        (row.StandardLoaded ? "" : " · needs rearming"), track);
                }
                project.SetRoster(state.Units.Where(unit => units.ContainsKey(unit.Id)).ToArray(), state.Pilots);
                data.SettledTracks = data.SettledTracks.Append(track).ToArray();
                return null;
            }, settlement: true);
    }
}
