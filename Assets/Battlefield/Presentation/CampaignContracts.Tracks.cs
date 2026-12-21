using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContracts
    {
        internal ICampaignMonthlyRule QuoteHire(string id) => Action((project, state, ledger) =>
        {
            var contract = ledger.Active;
            var track = Next(contract);
            if (track?.Id != id || track.Deployment != null || track.QuoteTrack != null) return "No new hire quote is available for this track.";
            int experience = Two(project, "hire/experience");
            int size = ContractRules.HireWeight(Two(project, "hire/class"));
            int skill = ContractRules.HireSkill(experience, project.Roll("hire/skill", "Temporary hire skill", 6));
            int pick = project.Roll("hire/profile", "Temporary hire candidate", int.MaxValue);
            track.Quote = catalog.Quote(state, contract, track, size, skill, ContractRules.HireQuote(size, experience), pick);
            track.QuoteTrack = id;
            project.Record("hire-quote", track.Quote == null ? "No eligible temporary hire matched the roll" :
                $"Temporary hire quote · {track.Quote.TrackHirePrice:N0} C-Bills per track", id);
            return null;
        });

        internal ICampaignMonthlyRule Prepare(string id, int scale, Guid[] selection, bool useQuote = false, IDictionary<Guid, int> extras = null) =>
            Action((project, state, ledger) =>
            {
                var contract = ledger.Active;
                var track = Next(contract);
                if (track?.Id != id || track.Deployment != null || track.Month != state.Month || state.Travel.HasValue ||
                    contract.Offer.System != state.LocationSystemId || scale > contract.Scale ||
                    CampaignPersonnel.Read(state).Ended)
                    return "This track is unavailable for deployment.";
                var chosen = selection;
                if (RosterBlock(state, chosen, scale, false, contract, out int pv, out _) is string issue) return issue;
                if (MusterBarracks(project, state, track, extras, ref chosen) is string invalidMuster) return invalidMuster;
                state = project.Snapshot();
                if (RosterBlock(state, chosen, scale, false, contract, out pv, out _, track.Detachments) is string musterBlock) return musterBlock;
                if (useQuote)
                {
                    if (track.Quote == null) return "There is no contract-authored quote.";
                    var quote = track.Quote;
                    project.ApplyModule(personnel.AcceptHire(quote, scale, chosen));
                    var projected = project.Snapshot();
                    if (!projected.Units.Any(row => row.Id == quote.Unit.Id)) return "The temporary hire could not be signed.";
                    chosen = chosen.Append(quote.Unit.Id).ToArray();
                    state = projected;
                    if (RosterBlock(state, chosen, scale, false, contract, out pv, out _, track.Detachments) is string blocked) return blocked;
                }
                var career = CampaignPersonnel.Read(state);
                var deployment = state.Units.Where(unit => chosen.Contains(unit.Id)).ToArray();
                var permanent = deployment.Where(unit => !unit.PilotId.HasValue || career.Find(unit.PilotId.Value)?.Temporary != true)
                    .Select(unit => unit.Id).ToArray();
                if (deployment.Length != permanent.Length && (pv >= scale * 100 || permanent.Length == 0 ||
                    RosterBlock(state, permanent, scale, false, contract, out int permanentPv, out _, track.Detachments) != null || permanentPv >= scale * 80))
                    return "Temporary hires require a permanent roster below 80 PV per Scale and a final force below the Track PV cap.";
                if (pv * 3 < scale * 200) return "Field at least two-thirds of this Track Scale’s Combat PV, including hires.";
                var hired = state.Units.Where(unit => chosen.Contains(unit.Id) && unit.PilotId.HasValue &&
                    CampaignPersonnel.Read(state).Find(unit.PilotId.Value)?.Temporary == true &&
                    (!useQuote || unit.Id != track.Quote.Unit.Id)).ToArray();
                long extra = 0;
                foreach (var unit in hired)
                {
                    var previous = contract.Tracks.FirstOrDefault(row => row.Quote?.Unit.Id == unit.Id);
                    if (previous?.Quote?.TrackHirePrice is not long fee) return "Missing recurring temporary-hire quote.";
                    extra = checked(extra + fee);
                }
                if (extra > project.ProjectedBalance || extra > 0 && CampaignEconomy.Read(state).Debt > 0)
                    return "The selected temporary hires require available cash.";
                if (extra > 0) project.Post("hire-renew", "Temporary hire track fees", -extra, id);
                track.Scale = scale;
                track.Deployment = chosen.OrderBy(unit => unit).ToArray();
                track.Bsp = ForceScaleDefinition.For((ForceScale)scale).Value.AvailableBsp(pv);
                int command = ContractRules.Value(ContractTerm.Command, contract.Terms[4]);
                track.Command = (ContractCommand)Math.Max(0, command - (contract.CommandDowngrade ? 1 : 0));
                contract.CommandDowngrade = false;
                track.CommandRoll = track.Command switch
                {
                    ContractCommand.Independent => project.Roll("command", "Independent complication die", 6),
                    ContractCommand.Liaison => project.Roll("command", "Liaison complication die", 6) + 2,
                    ContractCommand.House => Two(project, "command") + 1,
                    _ => Two(project, "command") + 3
                };
                if (track.CommandRoll == 1)
                {
                    track.TerrainPieces = project.Roll("terrain-pieces", "Adjustable terrain pieces", 6);
                    track.TerrainShift = project.Roll("terrain-shift", "Terrain movement inches", 6);
                }
                track.NextInitiativeReroll = contract.Tracks.LastOrDefault(t => t.Outcome is TrackOutcome.Success or TrackOutcome.Failure)
                    ?.CommandRoll == 8 ? 1 : 0;
                project.Record("deployment", $"Deployment prepared · Scale {scale} · {pv} PV · {track.Bsp} BSP", id);
                project.Record("complication", Complication(track.CommandRoll), id);
                return null;
            });

        internal ICampaignMonthlyRule Settle(CampaignTrackResult result) => Action((project, state, ledger) =>
        {
            var contract = ledger.Active;
            var track = Next(contract);
            if (result == null || track == null || track.Id != result.Track || track.Deployment == null ||
                result.Equipment == null || result.Personnel?.Pilots == null ||
                result.Equipment.Any(row => row == null) || result.Personnel.Pilots.Any(row => row == null) ||
                !ValidateSalvage(result.Salvage, track.Deployment) ||
                !result.Equipment.Select(row => row.UnitId).OrderBy(id => id).SequenceEqual(track.Deployment) ||
                !result.Personnel.Pilots.Select(row => row.UnitId).OrderBy(id => id).SequenceEqual(result.Equipment.Where(row => row.Participated)
                    .Select(row => row.UnitId).OrderBy(id => id)) ||
                result.Objectives < 0 || result.TotalObjectives < result.Objectives || result.EnemyObjectives < 0 ||
                result.Vp < 0 || result.EnemyVp < 0 || result.OpposingPermanentPv < 0)
                return "A complete authorized tactical result is required for the current prepared track.";
            var crew = state.Units.ToDictionary(unit => unit.Id, unit => unit.PilotId);
            if (result.Personnel.Pilots.Any(row => !crew.TryGetValue(row.UnitId, out var assigned) || assigned != row.PilotId))
                return "Track personnel must match the prepared equipment.";
            bool won = !result.Breached && ContractRules.Won(result.Objectives, result.Vp, result.EnemyVp);
            long pay = result.Breached ? 0 : ContractRules.CombatPay(track.Scale, result.Objectives, result.TotalObjectives, result.EnemyObjectives,
                result.Vp, result.EnemyVp, result.Equipment.Any(row => row.Destroyed || row.Crippled &&
                    CampaignWorkshop.TrackCondition(state, row.UnitId)?.Crippled != true));
            var submitted = result.Personnel;
            project.ApplyModule(personnel.ResolveTrack(new CampaignPersonnelResult
            {
                TrackId = track.Id, Scale = track.Scale, CombatPay = pay, Successful = won,
                Allocation = submitted.Allocation, Mvp = submitted.Mvp,
                Pilots = submitted.Pilots.Where(pilot => track.Detachments.All(group => group.Pilot != pilot.PilotId)).ToArray()
            }));
            project.ApplyModule(workshop.RecordTrack(track.Id, contract.Offer.Id, result.Equipment));
            track.Outcome = won ? TrackOutcome.Success : TrackOutcome.Failure;
            track.Salvage = result.Salvage ?? Array.Empty<CampaignSalvageCandidate>();
            if (!result.Breached)
            {
                bool enemyWon = ContractRules.Won(result.EnemyObjectives, result.EnemyVp, result.Vp);
                SettleSalvage(project, state, ledger, track, won, enemyWon, result.Equipment);
                strategic?.Settle(project, state, contract.Offer, track.Id, won ? 1 : enemyWon ? -1 : 0, result.OpposingPermanentPv);
            }
            var hireRoster = CampaignPersonnel.Read(state);
            var lost = CampaignWorkshop.Read(project.Snapshot());
            track.HireLiabilities = state.Units.Where(unit => track.Deployment.Contains(unit.Id) && unit.PilotId.HasValue &&
                hireRoster.Find(unit.PilotId.Value)?.Temporary == true && lost.Find(unit.Id)?.Lost == true)
                .Select(unit => new CampaignHireLiability { LostUnit = unit.Id, Pilot = unit.PilotId.Value, Variant = unit.VariantId,
                    Kind = catalog.TryUnit(state, unit, false, out var definition) ? definition.Profile.Kind : throw new InvalidOperationException("Missing hire unit profile.") })
                .ToArray();
            DemobilizeBarracks(project, track, result.Equipment);
            if (!result.Breached && track.CommandRoll == 3)
            {
                track.CargoBonus = 2_500_000L * track.Scale;
                project.Post("cargo-bonus", "Command complication cargo bonus", track.CargoBonus, track.Id);
                project.ApplyModule(economy.RepayReceiptDebt(track.CargoBonus, "cargo-debt"));
            }
            if (result.UnauthorizedDestruction) project.ChangeReputation(-1, contract.Offer.Employer, -1);
            (track.Objectives, track.EnemyObjectives, track.Vp, track.EnemyVp, track.Pay) =
                (result.Objectives, result.EnemyObjectives, result.Vp, result.EnemyVp, pay);
            project.ResolveAction(track.Id);
            project.Record("track-result", $"{track.Mission} · {track.Outcome} · {track.Vp} to {track.EnemyVp}", track.Id);
            if (result.Breached) Archive(project, ledger, ContractOutcome.Breach);
            return null;
        });

        internal ICampaignMonthlyRule HireDisposition(string contractId, Guid pilotId, bool retain) =>
            Action((project, state, ledger) =>
            {
                var contract = ledger.Archive.FirstOrDefault(row => row.Offer.Id == contractId);
                var quote = contract?.Tracks.Select(track => track.Quote).FirstOrDefault(row => row?.Pilot.Id == pilotId);
                if (quote == null) return "No completed contract authored that hire.";
                if (contract.Tracks.SelectMany(track => track.HireLiabilities).Any(row => row.Pilot == pilotId && !row.Replacement.HasValue))
                    return "Settle the temporary-hire replacement first.";
                var career = CampaignPersonnel.Read(state).Find(pilotId);
                if (career is { Wounds: > 0, Dead: false }) return "Complete treatment for the temporary hire first.";
                var condition = CampaignWorkshop.TrackCondition(state, quote.Unit.Id);
                if (condition is { Lost: false } && (condition.Damage != CampaignRepairLevel.Fit || condition.Job != null))
                    return "Complete repairs on the hired equipment first.";
                long? price = null;
                if (retain)
                {
                    if (state.Units.All(unit => unit.Id != quote.Unit.Id)) return "The hired equipment was lost or is unavailable.";
                    if (economy.EquipmentEpv(quote.Unit.VariantId) is not long epv) return "The equipment price is unavailable.";
                    var record = CampaignPersonnel.Read(state).Find(pilotId);
                    long credit = (record?.PrepCredit ?? 0) + (record?.SkillCredit ?? 0);
                    price = checked(CampaignPricing.Purchase(epv) + Math.Max(1_500_000, credit));
                }
                project.ApplyModule(personnel.FinishHire(pilotId, contractId, retain, price));
                return null;
            });

        internal ICampaignMonthlyRule Claim(string contractId, string expenseId) => Action((project, state, ledger) =>
        {
            var contract = ledger.Active?.Offer.Id == contractId ? ledger.Active :
                ledger.Archive.FirstOrDefault(row => row.Offer.Id == contractId);
            var expense = CampaignWorkshop.Read(state).Expenses.FirstOrDefault(row => row.Id == expenseId && row.Contract == contractId);
            if (contract == null || expense == null || contract.Outcome == ContractOutcome.Breach ||
                expense.Settled) return "No eligible unpaid support expense belongs to this contract.";
            int support = Math.Max(0, contract.Terms[2] - expense.SupportPenalty);
            if (support <= 1) return "The support terms do not cover this expense.";
            project.ApplyModule(workshop.Reimburse(contractId, expenseId, support >= 9 ? WorkshopSupport.Battle : WorkshopSupport.Straight,
                ContractRules.Value(ContractTerm.Support, support)));
            return null;
        });

        internal static CampaignContract AgreementForTrack(CampaignState state, string trackId)
        {
            var registry = Read(state);
            if (registry.Active?.Tracks.Any(track => track.Id == trackId) == true) return registry.Active;
            return registry.Archive.FirstOrDefault(contract => contract.Tracks.Any(track => track.Id == trackId));
        }

        internal static string Complication(int roll) => roll switch
        {
            1 => "Terrain adjustment before deployment", 2 => "Local ammunition shortage after the track",
            3 => "Cargo trading bonus after the track", 4 => "No command complication",
            5 => "Reduced woods targeting protection", 6 => "Optional home edge shift",
            7 => "Opponent critical table reroll", 8 => "Opponent initiative reroll on the following track",
            9 => "Opposing turn-two infantry reinforcements", 10 => "Opposing ground-support reinforcements",
            11 => "Reduced employer support during the repair interval", 12 => "Weapon hit before deployment",
            13 => "Additional Strike support", 14 => "Opponent initiative bonus", 15 => "Additional procurement rolls",
            _ => "Resolve command complication from its published result"
        };
    }
}
