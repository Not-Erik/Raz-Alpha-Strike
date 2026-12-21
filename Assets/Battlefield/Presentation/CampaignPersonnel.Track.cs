using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class CampaignHireOffer
    {
        public string ContractId;
        public CampaignUnit Unit;
        public CampaignPilot Pilot;
        public long? TrackHirePrice;
    }

    internal sealed partial class CampaignPersonnel
    {
        internal ICampaignMonthlyRule ResolveTrack(CampaignPersonnelResult result) => Action((transaction, state, ledger) =>
        {
            if (result == null || string.IsNullOrWhiteSpace(result.TrackId) || ledger.SettledTracks.Contains(result.TrackId, StringComparer.Ordinal) ||
                result.Scale is < 1 or > 3 || result.Pilots == null || result.CombatPay < 0 || result.Allocation < 0 ||
                result.Allocation > Math.Min(result.CombatPay, result.Scale * 2_000_000L) ||
                result.Pilots.Any(row => row == null || !row.Allocate.Valid) ||
                result.Pilots.Select(row => row.PilotId).Distinct().Count() != result.Pilots.Count)
                return "Invalid or already settled track result.";
            var units = state.Units.ToDictionary(row => row.Id);
            var pilots = state.Pilots.ToDictionary(row => row.Id);
            var crew = new List<(CampaignTrackPilot Input, CampaignPilot Pilot, CampaignCareerRecord Career, CampaignPilotFate Fate)>();
            var opening = state.Extensions.FirstOrDefault(row => row.Id == CampaignCreation.ExtensionId);
            bool protectedCommander = opening.Id != null && CampaignCreation.ReadOpeningRoster(opening).Survival == CommanderSurvival.Protected;
            foreach (var row in result.Pilots.OrderBy(row => row.PilotId))
            {
                if (!pilots.TryGetValue(row.PilotId, out var pilot) || !units.TryGetValue(row.UnitId, out var unit) || unit.PilotId != pilot.Id)
                    return "Track crew must match the current assignment or an accepted temporary hire.";
                var record = Record(state, ledger, pilot);
                if (record.Dead || record.Departed) return "A retired or deceased pilot cannot appear in a new track.";
                string key = pilot.Id.ToString("N");
                int roll = row.Destroyed && !row.KilledCritical ?
                    transaction.Roll("wound-a/" + key, pilot.Name + " wound check die 1", 6) +
                    transaction.Roll("wound-b/" + key, pilot.Name + " wound check die 2", 6) : 0;
                var fate = CampaignPersonnelRules.Survival(row.Destroyed, row.KilledCritical, row.Stunned, roll);
                if (fate == CampaignPilotFate.Killed && state.CommanderId == pilot.Id && protectedCommander)
                {
                    fate = CampaignPilotFate.Wounded;
                    transaction.Record("protected/" + key, "Protected commander survived with an injury", key);
                }
                crew.Add((row, pilot, record, fate));
            }
            if (result.Mvp.HasValue && !crew.Any(row => row.Pilot.Id == result.Mvp && row.Fate != CampaignPilotFate.Killed &&
                !row.Input.Captured && !row.Career.Temporary))
                return "MVP must be a surviving permanent participant.";
            int halfShares = crew.Where(row => !row.Career.Temporary).Sum(row => row.Career.IsBattleArmor ? 1 : 2);
            if (halfShares == 0 && result.Allocation != 0) return "There are no permanent participants to allocate combat pay to.";

            if (result.CombatPay > 0)
            {
                if (economy == null) return "A track receipt requires a campaign economy.";
                transaction.ApplyModule(economy.CombatIncome(result.CombatPay, result.TrackId));
            }
            long distributable = transaction.ProjectedBalance - state.Treasury;
            long payroll = 0;
            foreach (var row in crew)
            {
                var pilot = row.Pilot;
                var record = row.Career;
                string key = pilot.Id.ToString("N");
                long share = row.Fate != CampaignPilotFate.Killed && !record.Temporary && !row.Input.Captured ?
                    CampaignPersonnelRules.CombatShare(result.Allocation, halfShares, record.IsBattleArmor) : 0;
                long bonus = result.Mvp == pilot.Id ? CampaignPersonnelRules.MvpBonus : 0;
                if (row.Input.Allocate.Total != share + bonus)
                    return $"{pilot.Name} must allocate exactly {share + bonus:N0} C-Bills of training credit.";
                payroll = checked(payroll + share);
                record.CombatEarnings = checked(record.CombatEarnings + share + bonus);
                ApplyInvestment(ref pilot, record, row.Input.Allocate);
                if (row.Fate == CampaignPilotFate.Wounded)
                {
                    string employer = CampaignContracts.AgreementForTrack(state, result.TrackId)?.Offer.Id;
                    record.WoundContract = record.Wounds == 0 || record.WoundContract == employer ? employer : null;
                    record.WoundTrack = record.WoundContract == null ? null : result.TrackId;
                    record.Wounds = checked(record.Wounds + CampaignPersonnelRules.WoundsPerInjury);
                }
                if (row.Fate == CampaignPilotFate.Killed)
                {
                    record.Dead = true;
                    var unit = units[row.Input.UnitId];
                    unit.PilotId = null;
                    units[unit.Id] = unit;
                    if (state.CommanderId == pilot.Id)
                    {
                        ledger.Ended = true;
                        ledger.ActiveCommand = null;
                        transaction.Record("campaign-ended", "Commander killed · Campaign ended", key);
                    }
                }
                if (row.Input.Captured && !record.Dead)
                {
                    record.Captured = record.Departed = true;
                    var unit = units[row.Input.UnitId];
                    unit.PilotId = null;
                    units[unit.Id] = unit;
                }
                if (record.Temporary && result.Successful && !record.Dead && !record.Captured) record.SuccessfulHireTrack = true;
                if (bonus != 0) transaction.Record("mvp/" + key, $"MVP · {pilot.Name} · {bonus:N0} training credit", key);
                string label = "Track · " + (row.Input.Captured ? "Captured" : row.Fate.ToString());
                Service(record, state.Month, label, result.TrackId);
                transaction.Record("service/" + key, $"{pilot.Name} · {row.Fate}" +
                    (share == 0 ? "" : $" · {share:N0} training credit"), result.TrackId);
                Store(ledger, record);
                pilots[pilot.Id] = pilot;
            }
            if (payroll > distributable) return "Combat pay remaining after mandatory debt repayment cannot fund this allocation.";
            if (payroll > 0) transaction.Post("pilot-awards", "Pilot combat-pay allocations", -payroll, result.TrackId);
            transaction.SetRoster(state.Units.Select(row => units[row.Id]).ToArray(), state.Pilots.Select(row => pilots[row.Id]).ToArray());
            ledger.SettledTracks = ledger.SettledTracks.Append(result.TrackId).ToArray();
            transaction.ResolveAction(result.TrackId);
            transaction.Record("track", "Personnel track result recorded", result.TrackId);
            return null;
        });

        internal ICampaignMonthlyRule AcceptHire(CampaignHireOffer offer, int scale, Guid[] selectedUnits) =>
            Action((transaction, state, ledger) =>
            {
                if (offer == null || string.IsNullOrWhiteSpace(offer.ContractId) || offer.TrackHirePrice is not long price || price < 0 ||
                    offer.Pilot.Id == Guid.Empty || offer.Unit.Id == Guid.Empty || string.IsNullOrWhiteSpace(offer.Pilot.Name) ||
                    offer.Pilot.Skill is < 0 or > 7 || scale is < 1 or > 3 || selectedUnits == null ||
                    selectedUnits.Distinct().Count() != selectedUnits.Length) return "An explicit valid contract hire quote is required.";
                if (state.Pilots.Any(row => row.Id == offer.Pilot.Id) || state.Units.Any(row => row.Id == offer.Unit.Id))
                    return "This hire is already registered.";
                if (price > state.Treasury || price > 0 && CampaignEconomy.Read(state).Debt > 0)
                    return "The temporary hire needs available cash.";
                var hired = offer.Unit;
                if (!Definition(hired, offer.Pilot.Skill, out var profile) || catalog.GetHistoricalAvailability(hired.VariantId,
                    state.Month / 100) != HistoricalAvailability.ListedInEra) return "The hire's unit is unavailable in this era.";
                var pilots = state.Pilots.ToDictionary(pilot => pilot.Id);
                long total = 0, withoutHires = 0;
                int capacity = 0;
                foreach (Guid id in selectedUnits)
                {
                    var unit = state.Units.FirstOrDefault(row => row.Id == id);
                    if (unit.PilotId is not Guid crew || !pilots.TryGetValue(crew, out var pilot) ||
                        ledger.Find(crew) is { Dead: true } or { Departed: true } || !Definition(unit, pilot.Skill, out var definition))
                        return "The proposed track roster contains unavailable equipment or personnel.";
                    bool temporary = ledger.Find(crew)?.Temporary == true;
                    if (temporary && ledger.Find(crew).HireContract != offer.ContractId)
                        return "A temporary hire can serve only on its own contract.";
                    long pv = CombatPointValue.Adjust(definition.Profile.Pv, pilot.Skill);
                    total += pv;
                    if (!temporary) withoutHires += pv;
                    capacity += ForceScaleDefinition.UnitCapacity(definition.Profile);
                }
                long hirePv = CombatPointValue.Adjust(profile.Profile.Pv, offer.Pilot.Skill);
                if (withoutHires >= scale * 80 || total + hirePv >= scale * 100 ||
                    capacity + ForceScaleDefinition.UnitCapacity(profile.Profile) > scale * 8)
                    return "The temporary hire exceeds the published hiring gate, Combat PV or capacity limit.";
                hired.PilotId = offer.Pilot.Id;
                string key = offer.Pilot.Id.ToString("N");
                var record = Record(state, ledger, offer.Pilot);
                record.Temporary = true;
                record.HireContract = offer.ContractId;
                record.HireUnit = hired.Id;
                record.Specialty = Specialty(profile.Profile.Kind);
                if (offer.Pilot.Skill > 4) record.PrepCredit = CampaignPersonnelRules.PrepThreshold(offer.Pilot.Skill, record.IsBattleArmor);
                if (offer.Pilot.Skill < 4) record.SkillCredit = CampaignPersonnelRules.Threshold(CampaignTraining.Skill,
                    offer.Pilot.Skill, record.IsBattleArmor);
                Service(record, state.Month, "Accepted temporary hire", offer.ContractId);
                Store(ledger, record);
                transaction.SetRoster(state.Units.Append(hired).ToArray(), state.Pilots.Append(offer.Pilot).ToArray());
                if (price > 0) transaction.Post("temporary-hire", "Temporary hire fee", -price, key);
                transaction.Record("signed-hire", "Temporary hire joined · " + offer.Pilot.Name, key);
                return null;
            });

        internal ICampaignMonthlyRule FinishHire(Guid id, string contractId, bool retain, long? permanentQuote) =>
            Action((transaction, state, ledger) =>
            {
                var record = ledger.Find(id);
                if (record == null || !record.Temporary || record.Departed || record.HireContract != contractId || !record.HireUnit.HasValue)
                    return "This contract hire is unavailable.";
                if (retain && (record.Dead || !record.SuccessfulHireTrack || permanentQuote is not long price || price < 0 ||
                    price > state.Treasury || price > 0 && CampaignEconomy.Read(state).Debt > 0))
                    return "Permanent hire requires a surviving pilot, a successful track and an affordable contract quote.";
                if (retain)
                {
                    if (permanentQuote.Value > 0) transaction.Post("retain-hire", "Retained temporary hire", -permanentQuote.Value, id.ToString("N"));
                    record.Temporary = false;
                    record.HireUnit = null;
                }
                else
                {
                    record.Departed = true;
                    transaction.SetRoster(state.Units.Where(unit => unit.Id != record.HireUnit).ToArray(), state.Pilots);
                }
                Service(record, state.Month, retain ? "Joined permanently" : "Temporary contract ended", contractId);
                transaction.Record("hire-end", retain ? "Temporary hire retained" : "Temporary hire released", id.ToString("N"));
                Store(ledger, record);
                return null;
            });
    }
}
