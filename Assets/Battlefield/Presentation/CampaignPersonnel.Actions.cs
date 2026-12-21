using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignPersonnel
    {
        internal ICampaignMonthlyRule RegisterRecruit(CampaignPilot pilot) => Action((transaction, state, ledger) =>
        {
            if (ledger.Find(pilot.Id) != null) return "This recruit is already listed.";
            var record = Record(state, ledger, pilot);
            Service(record, state.Month, "Joined the company");
            Store(ledger, record);
            return null;
        });

        internal ICampaignMonthlyRule ReleaseOnSale(Guid pilotId, string variant) => Action((transaction, state, ledger) =>
        {
            var pilot = state.Pilots.Single(row => row.Id == pilotId);
            var record = Record(state, ledger, pilot);
            Service(record, state.Month, "Moved to reserves after equipment sale", variant);
            Store(ledger, record);
            return null;
        });

        internal ICampaignMonthlyRule Assign(Guid id, Guid? destination) => PilotAction(id, (transaction, state, ledger, pilot, record) =>
        {
            if (state.PendingActions.Length != 0 && !CampaignContracts.CanAssignForPendingTrack(state) || CampaignContracts.DebtRepairOnly(state))
                return "Crew assignments are locked during this campaign action.";
            var previous = state.Units.FirstOrDefault(unit => unit.PilotId == id);
            if (previous.PilotId == id && previous.Id == destination || previous.Id == Guid.Empty && !destination.HasValue)
                return "The pilot is already in that assignment.";
            string reference = null;
            if (destination is Guid unitId)
            {
                var unit = state.Units.FirstOrDefault(row => row.Id == unitId);
                if (unit.Id == Guid.Empty || unit.PilotId.HasValue || ledger.Records.Any(row => row.Temporary && row.HireUnit == unitId))
                    return "Choose an owned equipment slot without an assigned pilot.";
                if (!Definition(unit, pilot.Skill, out var profile)) return "The unit profile is unavailable.";
                if (ValidateAbilities(unit, pilot.Skill, record.Spa, state.CommanderId == pilot.Id) is string issue) return issue;
                if (SetSpecialty(record, pilot, Specialty(profile.Profile.Kind)) is string conflict) return conflict;
                reference = unit.VariantId;
            }
            var units = state.Units.Select(unit =>
            {
                if (unit.PilotId == id) unit.PilotId = null;
                if (unit.Id == destination) unit.PilotId = id;
                return unit;
            }).ToArray();
            transaction.SetRoster(units, state.Pilots);
            string label = destination.HasValue ? "Assigned to equipment" : "Assigned to reserves";
            Service(record, state.Month, label, reference);
            transaction.Record("assignment", label + " · " + pilot.Name, id.ToString("N"));
            return null;
        }, allowPending: true);

        private static string SetSpecialty(CampaignCareerRecord record, CampaignPilot pilot, CampaignCrewSpecialty specialty)
        {
            if (!Enum.IsDefined(typeof(CampaignCrewSpecialty), specialty)) return "Choose a valid crew specialization.";
            if (record.Specialty.HasValue) return record.Specialty == specialty ? null :
                "This pilot is specialized for " + record.Specialty + ".";
            record.Specialty = specialty;
            record.PrepCredit = pilot.Skill > 4 ? CampaignPersonnelRules.PrepThreshold(pilot.Skill, record.IsBattleArmor) : 0;
            record.SkillCredit = pilot.Skill < 4 ?
                CampaignPersonnelRules.Threshold(CampaignTraining.Skill, pilot.Skill, record.IsBattleArmor) : 0;
            return null;
        }

        internal ICampaignMonthlyRule ChooseSpecialty(Guid id, CampaignCrewSpecialty specialty) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (record.Specialty.HasValue) return "This pilot already has a crew specialization.";
                if (SetSpecialty(record, pilot, specialty) is string issue) return issue;
                Service(record, state.Month, "Crew specialization · " + specialty);
                transaction.Record("specialty", "Crew specialization · " + specialty, id.ToString("N"));
                return null;
            });

        internal string ValidateAbilities(CampaignUnit unit, int skill, string[] codes, bool commander)
        {
            if (!Definition(unit, skill, out _)) return "A compatible unit profile is required.";
            if (codes.Any(code => PilotRules.TrainingCost(code) <= 0)) return "A saved ability has no supported tactical rule.";
            if (!commander && codes.Contains("Tactical Genius", StringComparer.OrdinalIgnoreCase)) return "Tactical Genius requires the commander.";
            if (!catalog.TryCreateDefinition(unit.VariantId, skill, out var definition, out string reason,
                applyCutoff: false, spa: codes.Select(PilotRules.Tag).ToArray())) return reason;
            var training = definition.Profile.PilotTraining;
            if (training.ActiveAbilities.HasFlag(PilotAbility.JumpingJack) && definition.JumpMove == 0)
                return "Jumping Jack requires jump movement.";
            return training.Restriction;
        }

        internal ICampaignMonthlyRule EditIdentity(Guid id, BattlePilot edited) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (edited == null || edited.Id != id || string.IsNullOrWhiteSpace(edited.Name)) return "Enter a valid pilot identity.";
                var army = ArmyFilePilot.From(edited);
                army.Validate();
                pilot.Name = edited.Name;
                pilot.Callsign = edited.Callsign;
                pilot.FactionBornId = edited.FactionBorn;
                pilot.Appearance = JsonConvert.SerializeObject(army.Portrait, Formatting.None);
                record.CultureId = edited.CultureId;
                Replace(transaction, state, pilot);
                transaction.Record("identity", "Updated pilot identity · " + pilot.Name, id.ToString("N"));
                return null;
            });

        internal ICampaignMonthlyRule ChangeRecovery(Guid id) => PilotAction(id, (transaction, state, ledger, pilot, record) =>
        {
            if (!record.Temporary && state.PendingActions.Length != 0) return "Resolve the pending campaign action first.";
            record.MonthlyRecovery = !record.MonthlyRecovery;
            transaction.Record("recovery-policy", record.MonthlyRecovery ? "Scheduled monthly treatment" : "Paused monthly treatment", id.ToString("N"));
            return null;
        }, allowTemporary: true, allowPending: true);

        internal ICampaignMonthlyRule ToggleAutoEdge(Guid id) => PilotAction(id, (transaction, state, ledger, pilot, record) =>
        {
            record.AutoEdge = !record.AutoEdge;
            transaction.Record("edge-policy", record.AutoEdge ? "Enabled automated Edge" : "Disabled automated Edge", id.ToString("N"));
            return null;
        }, allowTemporary: true);

        internal ICampaignMonthlyRule HealBetweenTracks(Guid id, string completedTrack) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (string.IsNullOrWhiteSpace(completedTrack) || !ledger.SettledTracks.Contains(completedTrack, StringComparer.Ordinal))
                    return "A settled track is required for between-track treatment.";
                if (record.Service.Any(entry => entry.Month == state.Month && entry.Event == "Between-track treatment" && entry.Reference == completedTrack))
                    return "This pilot already received treatment after that track.";
                if (!record.Service.Any(entry => entry.Month == state.Month && entry.Event.StartsWith("Track · ", StringComparison.Ordinal) && entry.Reference == completedTrack))
                    return "This pilot did not participate in that track this month.";
                return Heal(transaction, record, 1, "Between-track treatment", completedTrack) == 1 ? null :
                    "No untreated wounds, treatment budget, or monthly healing capacity remains.";
            }, allowTemporary: true, allowPending: true);

        public void Project(CampaignMonthContext transaction)
        {
            var state = transaction.Snapshot();
            var ledger = Read(state);
            if (ledger.Ended)
            {
                transaction.RequireResolution("The commander was killed. This campaign has ended.");
                return;
            }
            bool changed = false;
            foreach (var record in ledger.Records)
            {
                if (!record.MonthlyRecovery || record.Dead || record.Departed || record.Wounds == 0) continue;
                changed |= Heal(transaction, record, 2, "Monthly treatment") > 0;
            }
            if (changed) Save(transaction, ledger);
        }

        private static int Heal(CampaignMonthContext transaction, CampaignCareerRecord record, int limit,
            string label, string reference = null)
        {
            int healed = record.RecoveryMonth == transaction.Month ? record.HealedThisMonth : 0;
            long cost = record.IsBattleArmor ? 100_000 : CampaignPersonnelRules.HealingPerWound;
            int count = Math.Min(Math.Min(limit, 2 - healed), record.Wounds);
            count = (int)Math.Min(count, Math.Max(0, transaction.ProjectedBalance) / cost);
            if (count == 0) return 0;
            transaction.Post("treatment/" + record.PilotId.ToString("N"), $"{label} · {count} wound(s)", -count * cost,
                record.PilotId.ToString("N"));
            record.RecoveryMonth = transaction.Month;
            record.HealedThisMonth = healed + count;
            record.Wounds -= count;
            if (record.WoundContract != null && record.WoundTrack != null)
                transaction.ApplyModule(CampaignWorkshop.Treatment(record.PilotId, record.WoundContract, record.WoundTrack, count * cost));
            if (record.Wounds == 0) record.WoundContract = record.WoundTrack = null;
            Service(record, transaction.Month, label, reference);
            return count;
        }

        internal long? NextTrainingCost(CampaignPilot pilot, CampaignCareerRecord record, CampaignTraining category)
        {
            bool ba = record.IsBattleArmor;
            return category switch
            {
                CampaignTraining.Skill when pilot.Skill > 4 => CampaignPersonnelRules.PrepThreshold(pilot.Skill - 1, ba) - record.PrepCredit,
                CampaignTraining.Skill when pilot.Skill > 0 =>
                    CampaignPersonnelRules.Threshold(category, pilot.Skill - 1, ba) - record.SkillCredit,
                CampaignTraining.Edge when CampaignPersonnelRules.EdgeRating(record.EdgeCredit, ba) < 10 =>
                    CampaignPersonnelRules.Threshold(category, CampaignPersonnelRules.EdgeRating(record.EdgeCredit, ba) + 1, ba) - record.EdgeCredit,
                CampaignTraining.EdgeAbilities when CampaignPersonnelRules.AbilitySlots(record.AbilityCredit, ba) < 5 =>
                    CampaignPersonnelRules.Threshold(category, CampaignPersonnelRules.AbilitySlots(record.AbilityCredit, ba) + 1, ba) - record.AbilityCredit,
                _ => null
            };
        }

        internal ICampaignMonthlyRule Train(Guid id, CampaignTraining category) => PilotAction(id, (transaction, state, ledger, pilot, record) =>
        {
            if (!record.Specialty.HasValue) return "Choose a permanent crew specialization first.";
            if (NextTrainingCost(pilot, record, category) is not long price || price <= 0) return "No further training is available in that category.";
            if (CampaignEconomy.Read(state).Debt != 0 || price > state.Treasury) return "Training requires available cash and cleared Warchest Debt.";
            var invest = new CampaignInvestment(category == CampaignTraining.Skill ? price : 0,
                category == CampaignTraining.Edge ? price : 0, category == CampaignTraining.EdgeAbilities ? price : 0);
            ApplyInvestment(ref pilot, record, invest);
            transaction.Post("training", $"{category} training · {pilot.Name}", -price, id.ToString("N"));
            Replace(transaction, state, pilot);
            Service(record, state.Month, $"{category} training");
            return null;
        });

        private static void ApplyInvestment(ref CampaignPilot pilot, CampaignCareerRecord record, CampaignInvestment investment)
        {
            bool ba = record.IsBattleArmor;
            long skill = investment.Skill;
            if (pilot.Skill > 4)
            {
                long prepaid = Math.Min(skill, CampaignPersonnelRules.PrepThreshold(4, ba) - record.PrepCredit);
                record.PrepCredit = checked(record.PrepCredit + prepaid);
                skill -= prepaid;
                while (pilot.Skill > 4 && record.PrepCredit >= CampaignPersonnelRules.PrepThreshold(pilot.Skill - 1, ba))
                    pilot.Skill--;
            }
            record.SkillCredit = checked(record.SkillCredit + skill);
            record.EdgeCredit = checked(record.EdgeCredit + investment.Edge);
            record.AbilityCredit = checked(record.AbilityCredit + investment.Abilities);
            while (pilot.Skill is > 0 and <= 4 && record.SkillCredit >= CampaignPersonnelRules.Threshold(CampaignTraining.Skill, pilot.Skill - 1, ba))
                pilot.Skill--;
        }

        internal ICampaignMonthlyRule LearnEdge(Guid id, CampaignEdgeUse use) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (!Enum.IsDefined(typeof(CampaignEdgeUse), use) || use <= CampaignEdgeUse.CriticalReroll ||
                    record.EdgeAbilities.Contains(use) || record.EdgeAbilities.Length >= CampaignPersonnelRules.AbilitySlots(
                        record.AbilityCredit, record.IsBattleArmor)) return "No eligible Edge ability slot is available.";
                var unit = state.Units.FirstOrDefault(row => row.PilotId == id);
                if (!Definition(unit, pilot.Skill, out var definition)) return "Assign a compatible unit before learning an Edge ability.";
                if (use == CampaignEdgeUse.CoolantFlush && !definition.Profile.TracksHeat ||
                    use == CampaignEdgeUse.JumpingJack && definition.JumpMove == 0 ||
                    use == CampaignEdgeUse.MeleeSpecialist && !definition.Profile.IsMech && !definition.Profile.HasAbility("MEL"))
                    return "This Edge ability requires a compatible profile.";
                record.EdgeAbilities = record.EdgeAbilities.Append(use).ToArray();
                Service(record, state.Month, "Learned Edge · " + use);
                transaction.Record("edge-ability", "Learned Edge · " + use, id.ToString("N"));
                return null;
            });

        internal ICampaignMonthlyRule SetSpa(Guid id, string code, bool remove) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (string.IsNullOrWhiteSpace(code) || record.Spa.Contains(code, StringComparer.OrdinalIgnoreCase) != remove)
                    return "That SPA selection is unavailable.";
                string[] next = remove ? record.Spa.Where(value => !value.Equals(code, StringComparison.OrdinalIgnoreCase)).ToArray() :
                    record.Spa.Append(code).ToArray();
                var unit = state.Units.FirstOrDefault(row => row.PilotId == id);
                if (!remove && ValidateAbilities(unit, pilot.Skill, next, state.CommanderId == id) is string issue) return issue;
                record.Spa = next;
                Service(record, state.Month, (remove ? "Removed SPA · " : "Trained SPA · ") + code);
                transaction.Record("spa", (remove ? "Removed SPA · " : "Trained SPA · ") + code, id.ToString("N"));
                return null;
            });

        internal ICampaignMonthlyRule LearnCommand(Guid id, CommandAbility command) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (state.CommanderId != id || !Enum.IsDefined(typeof(CommandAbility), command) ||
                    command == CommandAbility.RegionalSpecialization || record.Commands.Contains(command))
                    return "This command ability is unavailable for training.";
                long cost = CampaignCalendarEngine.CbillsPerSupportPoint * (record.Commands.Length == 0 ? 250L : record.Commands.Length == 1 ? 500L : 750L);
                if (CampaignMilitary.DiscountsCommand(state, command)) cost /= 2;
                if (cost > state.Treasury || CampaignEconomy.Read(state).Debt != 0) return "Command training requires available cash and cleared Warchest Debt.";
                record.Commands = record.Commands.Append(command).ToArray();
                Service(record, state.Month, "Learned command · " + command);
                transaction.Post("command", "Command training · " + command, -cost, id.ToString("N"));
                return null;
            });

        internal ICampaignMonthlyRule SelectCommand(Guid id, CommandAbility? command) =>
            PilotAction(id, (transaction, state, ledger, pilot, record) =>
            {
                if (state.CommanderId != id || command.HasValue && !record.Commands.Contains(command.Value))
                    return "Choose a trained command ability for the commander.";
                ledger.ActiveCommand = command;
                transaction.Record("active-command", "Selected command · " + (command?.ToString() ?? "None"), id.ToString("N"));
                return null;
            });
    }
}
