using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AlphaStrike.Battlefield
{
    internal sealed class WorkshopUnit
    {
        public Guid UnitId;
        public string Variant, DamageContract, DamageTrack, AmmoContract, AmmoTrack;
        public int Armor, Structure, Engine, FireControl, Movement, Weapon, Motive, BarracksSkillPenalty;
        public bool Crippled, Destroyed, Lost;
        public bool StandardLoaded = true, WeaponLoaded = true, ArtilleryLoaded = true;
        public SpecialMunitions WeaponAmmo;
        public ArtilleryAmmo ArtilleryAmmo;
        public WorkshopJob Job;
        public CampaignUnitCondition? Tactical;

        internal CampaignRepairLevel Damage => Lost ? CampaignRepairLevel.Lost : Destroyed ? CampaignRepairLevel.RecoverableDestroyed :
            Crippled ? CampaignRepairLevel.Crippled : (Structure > 0 || Engine > 0 || FireControl > 0 || Movement > 0 || Weapon > 0)
                ? CampaignRepairLevel.StructureOrCritical : (Armor > 0 || Motive > 0) ? CampaignRepairLevel.Armor : CampaignRepairLevel.Fit;

        internal void Restore()
        {
            (Armor, Structure, Engine, FireControl, Movement, Weapon, Motive, Crippled, Destroyed) = (0, 0, 0, 0, 0, 0, 0, false, false);
            Tactical = null;
        }
    }

    internal sealed class WorkshopJob
    {
        public string Activity, TargetVariant;
        public int DueMonth;
    }

    internal enum WorkshopExpenseKind { Repair, Rearm, Loss, Treatment }
    internal enum WorkshopSupport { Straight, Battle }

    internal sealed class WorkshopExpense
    {
        public string Id, Contract, Track;
        public WorkshopExpenseKind Kind;
        public long BaseAmount, Reimbursed;
        public int SupportPenalty;
        public bool Settled;
    }

    internal sealed class WorkshopLedger
    {
        public WorkshopUnit[] Units = Array.Empty<WorkshopUnit>();
        public WorkshopExpense[] Expenses = Array.Empty<WorkshopExpense>();
        public string[] SettledTracks = Array.Empty<string>();
        internal WorkshopUnit Find(Guid unitId) => Array.Find(Units, unit => unit.UnitId == unitId);
    }

    internal sealed class WorkshopBattleDamage
    {
        internal Guid UnitId;
        // Result carries the total carried-over damage at the end of the track.
        internal int Armor, Structure, Engine, FireControl, Movement, Weapon, Motive;
        internal bool Participated, Crippled, Destroyed, AmmoOrFuel, Crash, AutomaticRecovery, Captured;
        internal CampaignUnitCondition? Tactical;
    }

    internal readonly struct WorkshopEquipment
    {
        internal readonly string Chassis, Name;
        internal readonly decimal? Tons;
        internal readonly bool ClanOrMixed, Omni;
        internal readonly UnitDefinition Definition;
        internal WorkshopEquipment(string chassis, string name, decimal? tons, bool clanOrMixed, bool omni, UnitDefinition definition) =>
            (Chassis, Name, Tons, ClanOrMixed, Omni, Definition) = (chassis, name, tons, clanOrMixed, omni, definition);
    }

    internal interface IWorkshopCatalog
    {
        bool TryEquipment(string variant, out WorkshopEquipment equipment);
        bool RefitEligible(CampaignState state, string variant, string contractFaction);
        bool Facility(CampaignState state, WorkshopEquipment equipment);
        bool PilotCompatible(CampaignState state, CampaignUnit unit, string variant);
        IEnumerable<string> Variants(string chassis);
    }

    internal sealed partial class CampaignWorkshop : ICampaignMonthlyRule
    {
        internal const string ExtensionId = "assets/workshop";
        private readonly IWorkshopCatalog catalog;
        private readonly CampaignEconomy economy;
        public string Id => "assets";
        internal CampaignWorkshop(IWorkshopCatalog catalog, CampaignEconomy economy) => (this.catalog, this.economy) = (catalog, economy);

        internal static WorkshopLedger Read(CampaignState state)
        {
            var entry = state.Extensions.FirstOrDefault(row => row.Id == ExtensionId);
            if (entry.Id == null) return new WorkshopLedger();
            if (entry.Version != 1) throw new InvalidDataException("Unsupported Workshop save schema.");
            var data = JsonConvert.DeserializeObject<WorkshopLedger>(entry.Payload);
            if (data?.Units == null || data.Expenses == null || data.SettledTracks == null ||
                data.Units.Any(unit => unit == null || unit.UnitId == Guid.Empty || string.IsNullOrWhiteSpace(unit.Variant) ||
                    unit.Armor < 0 || unit.Structure < 0 || unit.Engine < 0 || unit.FireControl < 0 || unit.Movement < 0 || unit.Weapon < 0 || unit.Motive < 0 ||
                    unit.BarracksSkillPenalty is < 0 or > 7 ||
                    !Enum.IsDefined(typeof(SpecialMunitions), unit.WeaponAmmo) || !Enum.IsDefined(typeof(ArtilleryAmmo), unit.ArtilleryAmmo) ||
                    unit.Job is { } job && (!CampaignCalendar.Valid(job.DueMonth) || string.IsNullOrWhiteSpace(job.Activity))) ||
                data.Units.Select(unit => unit.UnitId).Distinct().Count() != data.Units.Length ||
                data.SettledTracks.Any(string.IsNullOrWhiteSpace) ||
                data.SettledTracks.Distinct(StringComparer.Ordinal).Count() != data.SettledTracks.Length ||
                data.Expenses.Any(row => row == null || string.IsNullOrWhiteSpace(row.Id) || row.BaseAmount < 0 ||
                    string.IsNullOrWhiteSpace(row.Contract) || string.IsNullOrWhiteSpace(row.Track) ||
                    row.SupportPenalty is < 0 or > 4 || row.Reimbursed < 0 || row.Reimbursed > row.BaseAmount || !Enum.IsDefined(typeof(WorkshopExpenseKind), row.Kind)) ||
                data.Expenses.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != data.Expenses.Length)
                throw new InvalidDataException("Invalid Workshop orders, expenses or condition data.");
            return data;
        }

        private static void Save(CampaignMonthContext project, WorkshopLedger data) =>
            project.SetExtension("workshop", 1, JsonConvert.SerializeObject(data, Formatting.None));

        internal static WorkshopUnit Unit(CampaignState state, WorkshopLedger data, CampaignUnit unit)
        {
            if (data.Find(unit.Id) is { } existing) return existing;
            var opening = state.Extensions.FirstOrDefault(row => row.Id == CampaignCreation.ExtensionId);
            var row = opening.Id == null ? null : CampaignCreation.ReadOpeningRoster(opening).Army.Units.FirstOrDefault(item => item.Id == unit.Id);
            return new WorkshopUnit { UnitId = unit.Id, Variant = unit.VariantId,
                WeaponAmmo = row?.WeaponAmmo ?? SpecialMunitions.None, ArtilleryAmmo = row?.ArtilleryAmmo ?? ArtilleryAmmo.Standard };
        }

        private static void Put(WorkshopLedger data, WorkshopUnit row) =>
            data.Units = data.Units.Where(unit => unit.UnitId != row.UnitId).Append(row).OrderBy(unit => unit.UnitId).ToArray();

        internal static bool BlocksSale(CampaignState state, Guid unit) =>
            Read(state).Find(unit) is { } condition && (condition.Job != null || condition.Damage != CampaignRepairLevel.Fit);

        internal static UnitDefinition Supply(CampaignState state, CampaignUnit unit, UnitDefinition definition)
        {
            var row = Unit(state, Read(state), unit);
            return definition.WithCampaignSupply(row.StandardLoaded,
                row.WeaponLoaded ? row.WeaponAmmo : SpecialMunitions.None,
                row.ArtilleryLoaded ? row.ArtilleryAmmo : ArtilleryAmmo.Standard);
        }

        internal static WorkshopUnit TrackCondition(CampaignState state, Guid unit) => Read(state).Find(unit);

        internal static int BarracksSkill(CampaignState state, Guid unit, int skill)
        {
            var track = CampaignContracts.Next(CampaignContracts.Current(state));
            var source = track?.Detachments.FirstOrDefault(group => group.Unit == unit)?.Barracks ?? unit;
            return Math.Min(7, skill + (TrackCondition(state, source)?.BarracksSkillPenalty ?? 0));
        }

        internal static string DeploymentBlock(CampaignState state, Guid unit)
        {
            var row = Read(state).Find(unit);
            if (row?.Job != null) return "Equipment is in the Workshop until " + MonthText(row.Job.DueMonth) + ".";
            return row?.Damage >= CampaignRepairLevel.RecoverableDestroyed ? "This equipment cannot deploy before recovery." : null;
        }

        internal static string MonthText(int month) => $"{month / 100:0000}-{month % 100:00}";
        internal bool Equipment(string id, out WorkshopEquipment equipment) => catalog.TryEquipment(id, out equipment);
        internal IEnumerable<string> Variants(string chassis) => catalog.Variants(chassis);

        private ICampaignMonthlyRule Action(Func<CampaignMonthContext, CampaignState, WorkshopLedger, string> apply, bool settlement = false) =>
            new Transaction(this, apply, settlement);

        private sealed class Transaction : ICampaignMonthlyRule
        {
            private readonly CampaignWorkshop workshop;
            private readonly Func<CampaignMonthContext, CampaignState, WorkshopLedger, string> apply;
            private readonly bool settlement;
            public string Id => workshop.Id;
            internal Transaction(CampaignWorkshop workshop, Func<CampaignMonthContext, CampaignState, WorkshopLedger, string> apply,
                bool settlement) => (this.workshop, this.apply, this.settlement) = (workshop, apply, settlement);
            public void Project(CampaignMonthContext project)
            {
                var state = project.Snapshot();
                var data = Read(state);
                if (!settlement && CampaignPersonnel.Read(state).Ended)
                { project.RequireResolution("The campaign has ended."); return; }
                if (apply(project, state, data) is string issue) project.RequireResolution(issue);
                else Save(project, data);
            }
        }

        private ICampaignMonthlyRule UnitAction(Guid id,
            Func<CampaignMonthContext, CampaignState, WorkshopLedger, CampaignUnit, WorkshopUnit, WorkshopEquipment, string> apply) =>
            Action((project, state, data) =>
            {
                var unit = state.Units.FirstOrDefault(row => row.Id == id);
                if (unit.Id == Guid.Empty || !catalog.TryEquipment(unit.VariantId, out var equipment))
                    return "The equipment profile is unavailable.";
                if (state.Travel.HasValue) return "Workshop services require a settled system.";
                if (CampaignContracts.DeploymentLocked(state, id)) return "This unit is already committed to the prepared deployment.";
                var condition = Unit(state, data, unit);
                if (condition.Job != null || condition.Lost) return "This unit is unavailable for the requested work.";
                var issue = apply(project, state, data, unit, condition, equipment);
                if (issue == null) Put(data, condition);
                return issue;
            });

        internal ICampaignMonthlyRule Paint(Guid id, string asset, string scheme) =>
            UnitAction(id, (project, state, data, unit, condition, equipment) =>
            {
                var selected = MechGameplayVisuals.RosterAsset(equipment.Definition, unit.ModelId, unit.PaintAssetId, unit.PaintSchemeId);
                if (string.IsNullOrWhiteSpace(scheme) || !DatabaseOverrides.ValidAssetId(asset) ||
                    MechGameplayVisuals.AssetIdFor(equipment.Definition, selected) != asset)
                    return "The miniature or paint scheme is unavailable.";
                unit.PaintAssetId = asset;
                unit.PaintSchemeId = scheme;
                project.SetRoster(state.Units.Select(row => row.Id == id ? unit : row).ToArray(), state.Pilots);
                project.Record("paint", "Painted " + equipment.Name, id.ToString("N"));
                return null;
            });

        private static void StartJob(CampaignMonthContext project, WorkshopUnit condition, string label, string target = null)
        {
            string activity = "workshop-" + condition.UnitId.ToString("N");
            int due = CampaignCalendar.Add(project.Month, 1);
            project.ScheduleActivity(new CampaignActivity
            {
                Id = activity, Kind = CampaignActivityKind.Repair, Label = label, RelatedId = condition.UnitId.ToString("N"), DueMonth = due
            });
            condition.Job = new WorkshopJob { Activity = activity, TargetVariant = target, DueMonth = due };
        }

        public void Project(CampaignMonthContext project)
        {
            var state = project.Snapshot();
            var data = Read(state);
            var units = state.Units.ToDictionary(unit => unit.Id);
            bool changed = false;
            foreach (var row in data.Units)
            {
                if (row.Job is not { } job || !project.Completed.Any(item => item.Id == job.Activity)) continue;
                if (!units.TryGetValue(row.UnitId, out var unit))
                {
                    project.RequireResolution("A Workshop order refers to missing equipment.");
                    continue;
                }
                if (job.TargetVariant is string target)
                {
                    if (!catalog.TryEquipment(target, out var fitted))
                    { project.RequireResolution("Restore the refit target profile before closing the Workshop order."); continue; }
                    unit.VariantId = target;
                    row.Variant = target;
                    units[unit.Id] = unit;
                    ResetForRefit(row, fitted.Definition);
                }
                else row.Restore();
                row.Job = null;
                project.Record("complete/" + unit.Id.ToString("N"), "Workshop work completed", unit.Id.ToString("N"));
                changed = true;
            }
            if (!changed) return;
            project.SetRoster(state.Units.Select(unit => units[unit.Id]).ToArray(), state.Pilots);
            Save(project, data);
        }

        private static void ResetForRefit(WorkshopUnit condition, UnitDefinition target)
        {
            if (ArmyDraft.LoadoutBlock(target, condition.WeaponAmmo, ArtilleryAmmo.Standard) != null)
                (condition.WeaponAmmo, condition.WeaponLoaded) = (SpecialMunitions.None, true);
            if (ArmyDraft.LoadoutBlock(target, SpecialMunitions.None, condition.ArtilleryAmmo) != null)
                (condition.ArtilleryAmmo, condition.ArtilleryLoaded) = (ArtilleryAmmo.Standard, true);
        }
    }
}
