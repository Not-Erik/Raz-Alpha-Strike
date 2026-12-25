using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal enum CampaignCrewSpecialty { Mech, GroundVehicle, Vtol, Infantry, BattleArmor }

    internal sealed class CampaignServiceEntry
    {
        public int Month;
        public string Event, Reference;
    }

    internal sealed class CampaignCareerRecord
    {
        public Guid PilotId;
        public int Wounds, RecoveryMonth, HealedThisMonth;
        public long PrepCredit, SkillCredit, EdgeCredit, AbilityCredit, CombatEarnings;
        public CampaignCrewSpecialty? Specialty;
        [JsonIgnore] internal bool IsBattleArmor => Specialty == CampaignCrewSpecialty.BattleArmor;
        public bool Dead, Captured, MonthlyRecovery, AutoEdge;
        public bool Temporary, Departed, SuccessfulHireTrack;
        public string CultureId, HireContract, WoundContract, WoundTrack;
        public Guid? HireUnit;
        public string[] Spa = Array.Empty<string>();
        public CampaignEdgeUse[] EdgeAbilities = Array.Empty<CampaignEdgeUse>();
        public CommandAbility[] Commands = Array.Empty<CommandAbility>();
        public CampaignServiceEntry[] Service = Array.Empty<CampaignServiceEntry>();
    }

    internal sealed class CampaignPersonnelLedger
    {
        public bool Ended;
        public CommandAbility? ActiveCommand;
        public string[] SettledTracks = Array.Empty<string>();
        public CampaignCareerRecord[] Records = Array.Empty<CampaignCareerRecord>();

        internal CampaignCareerRecord Find(Guid pilotId) => Array.Find(Records, record => record.PilotId == pilotId);
    }

    internal readonly struct CampaignInvestment
    {
        internal readonly long Skill, Edge, Abilities;
        internal CampaignInvestment(long skill, long edge, long abilities) => (Skill, Edge, Abilities) = (skill, edge, abilities);
        internal long Total => checked(Skill + Edge + Abilities);
        internal bool Valid => Skill >= 0 && Edge >= 0 && Abilities >= 0;
    }

    internal sealed class CampaignTrackPilot
    {
        internal Guid PilotId, UnitId;
        internal bool Destroyed, KilledCritical, Stunned, Captured;
        internal CampaignInvestment Allocate;
    }

    internal sealed class CampaignPersonnelResult
    {
        internal string TrackId;
        internal int Scale;
        internal long CombatPay, Allocation;
        internal Guid? Mvp;
        internal bool Successful;
        internal IReadOnlyList<CampaignTrackPilot> Pilots;
    }

    internal sealed partial class CampaignPersonnel : ICampaignMonthlyRule
    {
        internal const string ExtensionId = "personnel/career";
        private readonly LocalUnitDatabase catalog;
        private readonly CampaignEconomy economy;
        internal CampaignPersonnel(LocalUnitDatabase catalog, CampaignEconomy economy = null) => (this.catalog, this.economy) = (catalog, economy);
        public string Id => "personnel";

        internal static CampaignPersonnelLedger Read(CampaignState state)
        {
            var extension = state.Extensions.FirstOrDefault(row => row.Id == ExtensionId);
            if (extension.Id == null) return new CampaignPersonnelLedger();
            if (extension.Version != 1) throw new InvalidDataException("Unsupported campaign personnel schema.");
            var ledger = JsonConvert.DeserializeObject<CampaignPersonnelLedger>(extension.Payload);
            if (ledger?.Records == null || ledger.SettledTracks == null ||
                ledger.SettledTracks.Any(string.IsNullOrWhiteSpace) ||
                ledger.SettledTracks.Distinct(StringComparer.Ordinal).Count() != ledger.SettledTracks.Length ||
                ledger.Records.Any(record => record == null || record.PilotId == Guid.Empty ||
                    record.Wounds < 0 || record.PrepCredit < 0 || record.SkillCredit < 0 || record.EdgeCredit < 0 || record.AbilityCredit < 0 ||
                    record.CombatEarnings < 0 || record.HealedThisMonth is < 0 or > 2 ||
                    (record.RecoveryMonth != 0 && !CampaignCalendar.Valid(record.RecoveryMonth)) ||
                    record.Specialty.HasValue && !Enum.IsDefined(typeof(CampaignCrewSpecialty), record.Specialty.Value) ||
                    record.Spa == null || record.Spa.Any(string.IsNullOrWhiteSpace) || record.EdgeAbilities == null ||
                    record.EdgeAbilities.Distinct().Count() != record.EdgeAbilities.Length ||
                    record.EdgeAbilities.Any(use => !Enum.IsDefined(typeof(CampaignEdgeUse), use) || use <= CampaignEdgeUse.CriticalReroll) ||
                    record.Commands == null || record.Commands.Distinct().Count() != record.Commands.Length ||
                    record.Service == null || record.Service.Any(entry => entry == null || !CampaignCalendar.Valid(entry.Month) ||
                        string.IsNullOrWhiteSpace(entry.Event)) ||
                    record.Temporary && (string.IsNullOrWhiteSpace(record.HireContract) || !record.HireUnit.HasValue)) ||
                ledger.Records.Select(record => record.PilotId).Distinct().Count() != ledger.Records.Length)
                throw new InvalidDataException("Invalid personnel history or training records.");
            return ledger;
        }

        internal void Initialize(CampaignState state)
        {
            var ledger = new CampaignPersonnelLedger();
            foreach (var pilot in state.Pilots)
            {
                var record = Record(state, ledger, pilot);
                Service(record, state.Month, "Opening roster");
                Store(ledger, record);
            }
            state.Extensions = state.Extensions.Append(new CampaignExtension { Id = ExtensionId, Version = 1,
                Payload = JsonConvert.SerializeObject(ledger, Formatting.None) }).ToArray();
        }

        internal CampaignCareerRecord Record(CampaignState state, CampaignPersonnelLedger ledger, CampaignPilot pilot)
        {
            if (ledger.Find(pilot.Id) is { } found) return found;
            var opening = state.Extensions.FirstOrDefault(row => row.Id == CampaignCreation.ExtensionId);
            var source = opening.Id == null ? null : CampaignCreation.ReadOpeningRoster(opening).Army.Units
                .Select(unit => unit.Pilot).FirstOrDefault(row => row.Id == pilot.Id);
            var assignment = state.Units.FirstOrDefault(unit => unit.PilotId == pilot.Id);
            CampaignCrewSpecialty? field = assignment.Id != Guid.Empty && Definition(assignment, pilot.Skill, out var profile)
                ? Specialty(profile.Profile.Kind) : null;
            bool ba = field == CampaignCrewSpecialty.BattleArmor;
            return new CampaignCareerRecord
            {
                PilotId = pilot.Id, Specialty = field, CultureId = source?.CultureId,
                Spa = source?.Spa ?? Array.Empty<string>(),
                Service = state.History.Where(entry => entry.Kind == CampaignEventKind.Effect &&
                    entry.RelatedId == pilot.Id.ToString("N") && entry.Label.StartsWith("Recruited ", StringComparison.Ordinal))
                    .Select(entry => new CampaignServiceEntry { Month = entry.Month, Event = "Joined the company" }).ToArray(),
                PrepCredit = pilot.Skill > 4 ? CampaignPersonnelRules.PrepThreshold(pilot.Skill, ba) : 0,
                SkillCredit = pilot.Skill < 4 ? CampaignPersonnelRules.Threshold(CampaignTraining.Skill, pilot.Skill, ba) : 0
            };
        }

        internal static CampaignCrewSpecialty Specialty(UnitKind kind) => kind switch
        {
            UnitKind.BattleArmor => CampaignCrewSpecialty.BattleArmor,
            UnitKind.ConventionalInfantry => CampaignCrewSpecialty.Infantry,
            UnitKind.Vtol => CampaignCrewSpecialty.Vtol,
            UnitKind.CombatVehicle or UnitKind.SupportVehicle => CampaignCrewSpecialty.GroundVehicle,
            _ => CampaignCrewSpecialty.Mech
        };

        internal static void Store(CampaignPersonnelLedger ledger, CampaignCareerRecord record) =>
            ledger.Records = ledger.Records.Where(row => row.PilotId != record.PilotId).Append(record)
                .OrderBy(row => row.PilotId).ToArray();

        private static void Save(CampaignMonthContext transaction, CampaignPersonnelLedger ledger) =>
            transaction.SetExtension("career", 1, JsonConvert.SerializeObject(ledger, Formatting.None));

        private static void Service(CampaignCareerRecord record, int month, string text, string reference = null) =>
            record.Service = record.Service.Append(new CampaignServiceEntry { Month = month, Event = text, Reference = reference }).ToArray();

        internal bool Definition(CampaignUnit unit, int skill, out UnitDefinition definition)
        {
            definition = null;
            return catalog != null && unit.VariantId != null &&
                catalog.TryCreateDefinition(unit.VariantId, skill, out definition, out _, applyCutoff: false);
        }

        internal BattlePilot Identity(CampaignState state, CampaignPilot pilot)
        {
            var record = Record(state, Read(state), pilot);
            var parts = string.IsNullOrEmpty(pilot.Appearance) ? Array.Empty<ArmyPortraitPart>() :
                JsonConvert.DeserializeObject<ArmyPortraitPart[]>(pilot.Appearance) ?? Array.Empty<ArmyPortraitPart>();
            return new BattlePilot(pilot.Id, pilot.Name, pilot.Callsign, pilot.Skill,
                record.Spa.Select(code => PilotRules.TrainingCost(code) > 0 ? PilotRules.Tag(code) : new AbilityTag(code, "Unavailable SPA.")),
                parts.Select(part => new PortraitLayerChoice(part.LayerId, part.VariantId, part.ColorId)),
                pilot.FactionBornId, record.CultureId);
        }

        internal CampaignEdgeTrack EdgeForTrack(CampaignState state, IEnumerable<Guid> crew)
        {
            var ledger = Read(state);
            var edge = new CampaignEdgeTrack();
            foreach (var id in crew.Distinct())
            {
                var pilot = state.Pilots.FirstOrDefault(row => row.Id == id);
                if (pilot.Id == Guid.Empty) continue;
                var record = Record(state, ledger, pilot);
                if (!record.Dead && !record.Departed && !record.Temporary)
                    edge.Register(id, CampaignPersonnelRules.EdgeRating(record.EdgeCredit, record.IsBattleArmor), record.EdgeAbilities, record.AutoEdge);
            }
            return edge;
        }

        internal ICampaignMonthlyRule Action(Func<CampaignMonthContext, CampaignState, CampaignPersonnelLedger, string> apply) =>
            new PersonnelAction(this, apply);

        private sealed class PersonnelAction : ICampaignMonthlyRule
        {
            private readonly CampaignPersonnel personnel;
            private readonly Func<CampaignMonthContext, CampaignState, CampaignPersonnelLedger, string> apply;
            public string Id => personnel.Id;
            internal PersonnelAction(CampaignPersonnel owner, Func<CampaignMonthContext, CampaignState, CampaignPersonnelLedger, string> apply)
                => (personnel, this.apply) = (owner, apply);
            public void Project(CampaignMonthContext transaction)
            {
                var state = transaction.Snapshot();
                var ledger = Read(state);
                if (ledger.Ended) { transaction.RequireResolution("The commander was killed. This campaign has ended."); return; }
                if (apply(transaction, state, ledger) is string issue) transaction.RequireResolution(issue);
                else Save(transaction, ledger);
            }
        }

        private ICampaignMonthlyRule PilotAction(Guid id,
            Func<CampaignMonthContext, CampaignState, CampaignPersonnelLedger, CampaignPilot, CampaignCareerRecord, string> apply,
            bool allowTemporary = false, bool allowPending = false) => Action((transaction, state, ledger) =>
        {
            var pilot = state.Pilots.FirstOrDefault(row => row.Id == id);
            if (pilot.Id == Guid.Empty) return "This pilot is unavailable.";
            var record = Record(state, ledger, pilot);
            if (record.Dead || record.Departed || !allowTemporary && record.Temporary) return "This pilot is unavailable for this action.";
            if (CampaignContracts.DebtRepairOnly(state)) return "Only equipment repairs are permitted in this debt interval.";
            if (!allowPending && state.PendingActions.Length != 0) return "Resolve the pending campaign action first.";
            var issue = apply(transaction, state, ledger, pilot, record);
            if (issue == null) Store(ledger, record);
            return issue;
        });

        internal string PrepareTrackPilot(CampaignState state, Guid unitId, out UnitDefinition definition, out BattlePilot pilot)
        {
            definition = null;
            pilot = null;
            var unit = state.Units.FirstOrDefault(row => row.Id == unitId);
            if (CampaignWorkshop.DeploymentBlock(state, unitId) is string unavailable) return unavailable;
            var person = state.Pilots.FirstOrDefault(row => row.Id == unit.PilotId);
            var ledger = Read(state);
            if (ledger.Ended || person.Id == Guid.Empty || ledger.Find(person.Id) is { Dead: true } or { Departed: true })
                return "A living pilot must be assigned to this unit.";
            var record = Record(state, ledger, person);
            if (ValidateAbilities(unit, person.Skill, record.Spa, state.CommanderId == person.Id) is string issue) return issue;
            person.Skill = CampaignWorkshop.BarracksSkill(state, unitId, person.Skill);
            pilot = Identity(state, person);
            if (!catalog.TryCreateDefinition(unit.VariantId, person.Skill, out definition, out string reason, applyCutoff: false,
                spa: pilot.Abilities.ToArray())) return reason;
            string model = MechGameplayVisuals.RosterAsset(definition, unit.ModelId, unit.PaintAssetId, unit.PaintSchemeId);
            definition = CampaignWorkshop.Supply(state, unit, definition.WithVisual(model,
                unit.PaintAssetId == null && unit.PaintSchemeId != null ? unit.PaintSchemeId :
                    ArmyDraft.ResolvePaint(definition, unit.ModelId, unit.PaintAssetId, unit.PaintSchemeId)));
            return null;
        }

        internal CommandAbility? TrackCommand(CampaignState state, IEnumerable<Guid> deployedPilots)
        {
            var ledger = Read(state);
            return !ledger.Ended && state.CommanderId is Guid id && deployedPilots.Contains(id) &&
                ledger.Find(id) is { Dead: false } ? ledger.ActiveCommand : null;
        }

        private static void Replace(CampaignMonthContext transaction, CampaignState state, CampaignPilot updated) =>
            transaction.SetRoster(state.Units, state.Pilots.Select(row => row.Id == updated.Id ? updated : row).ToArray());
    }
}
