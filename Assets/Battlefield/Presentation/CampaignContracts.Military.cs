using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContracts
    {
        internal ICampaignMonthlyRule SetParentCommand(string parent) => CampaignMilitary.Action((project, state, service) =>
        {
            if (state.Career != CampaignCareer.Military || service.Parent != null ||
                !CampaignMilitary.Parents(state).Any(row => row.Id == parent)) return "Select an eligible parent command first.";
            service.Parent = parent;
            service.Faction = state.AllegianceFactionId;
            project.Record("parent", "Assigned parent command", parent);
            return null;
        });

        internal string AssignmentBlock(CampaignState state, ContractLedger ledger, out ContractSite[] sites,
            out ContractSite[] friendly, out string[] opponents)
        {
            sites = friendly = Array.Empty<ContractSite>();
            opponents = Array.Empty<string>();
            if (state.Career != CampaignCareer.Military) return "Military orders require an officer career.";
            if (CampaignPersonnel.Read(state).Ended) return "The campaign has ended.";
            if (state.Travel.HasValue) return "Finish travel before requesting orders.";
            if (ledger.Active != null) return "Complete the current assignment before requesting new orders.";
            if (state.PendingActions.Length > 0) return "Resolve the pending actions first.";
            if (CampaignMilitary.Read(state).Parent == null) return "Choose a parent command to request orders.";
            sites = catalog.Sites(state).OrderBy(site => site.Jumps).ThenBy(site => site.Id, StringComparer.Ordinal).ToArray();
            friendly = sites.Where(site => site.Faction == state.AllegianceFactionId).ToArray();
            opponents = sites.Select(site => site.Faction).Where(faction => faction != state.AllegianceFactionId)
                .Distinct(StringComparer.Ordinal).ToArray();
            if (friendly.Length == 0) return "No verified system of your faction is reachable within four jumps.";
            return opponents.Length == 0 ? "No dated opposing faction is reachable within four jumps." : null;
        }

        internal ICampaignMonthlyRule RequestOrders(Guid[] roster, bool autonomy) => Action((project, state, ledger) =>
        {
            if (AssignmentBlock(state, ledger, out var sites, out var friendly, out var opponents) is string blocked) return blocked;
            if (SigningBlock(state, roster, state.Scale, out _, out _) is string issue) return issue;
            var site = friendly[Pick(project, "orders/site", friendly.Length)];
            var front = catalog is CampaignContractCatalog region ? region.Fronts(state, sites)
                .FirstOrDefault(item => item.Employer == state.AllegianceFactionId) : default;
            string system = front.System ?? site.Id;
            if (!catalog.CanTravel(state, system)) return "The assigned system has no valid route.";
            var kind = ContractRules.Kind(Two(project, "orders/type"));
            if (front.Invasion != null) kind = front.Attack ? ContractKind.Invasion : ContractKind.Garrison;
            var terms = CampaignMilitary.Terms(CampaignMilitary.Rank(state), autonomy);
            var offer = new ContractOffer
            {
                Id = CampaignEconomy.LotId(state.Id, state.Month, $"orders/{state.Revision}").ToString("N"),
                Origin = state.LocationSystemId, System = system, Employer = site.Faction,
                Enemy = front.Enemy ?? opponents[Pick(project, "orders/enemy", opponents.Length)],
                Kind = kind, EmployerType = ContractEmployer.House, Focus = $"Assigned {kind}", Terms = terms,
                StrategicInvasion = front.Invasion, StrategicAttacker = front.Attack
            };
            int total = ContractRules.TrackCount(kind, Two(project, "orders/intensity"));
            ledger.Active = new CampaignContract
            {
                Offer = offer, Roster = roster.OrderBy(id => id).ToArray(), Scale = state.Scale, Terms = terms,
                Schedule = ContractRules.Schedule(ContractRules.Duration(kind), total, project.Roll("orders/timing", "Assignment schedule", 6))
            };
            ledger.Offers = Array.Empty<ContractOffer>();
            project.Record("orders", "Accepted assigned military duty", offer.Id);
            if (system == state.LocationSystemId) OpenMonth(project, ledger, receipt: true);
            return null;
        });

        internal string LocalEnlistmentFaction(CampaignState state) => catalog.Sites(state)
            .Where(site => site.Id == state.LocationSystemId && site.Faction != LocalUnitDatabase.MercenaryFactionKey)
            .Select(site => site.Faction).SingleOrDefault();

        internal ICampaignMonthlyRule Enlist() => CampaignMilitary.Action((project, state, service) =>
        {
            string faction = LocalEnlistmentFaction(state);
            if (state.Career != CampaignCareer.Mercenary || faction == null || service.BannedEmployers.Contains(faction))
                return "Enlistment requires an eligible local military faction.";
            service.Since = state.Month;
            service.Faction = faction;
            service.Parent = null;
            service.Rank = CampaignMilitary.EarnedRank(state.GeneralReputation);
            project.SetCareer(CampaignCareer.Military, faction);
            project.SetRoster(state.Units, state.Pilots.Select(pilot => WithAllegiance(pilot, faction)).ToArray());
            project.ApplyModule(economy.ClearServiceDebt());
            project.Record("enlisted", "Enlisted · company equipment placed under state ownership", faction);
            return null;
        });

        internal ICampaignMonthlyRule LeaveService(Guid[] retain, bool rogue) => CampaignMilitary.Action((project, state, service) =>
        {
            if (state.Career != CampaignCareer.Military || !rogue &&
                (state.Month < CampaignCalendar.Add(service.Since, 12) || catalog.HiringHall(state) == 0))
                return "Lawful discharge requires 12 months of service and a registered hiring hall.";
            if (!rogue && state.Activities.Length > 0) return "Finish active recovery and Workshop orders before transferring equipment.";
            var selected = (retain ?? Array.Empty<Guid>()).ToHashSet();
            int halfUnits = 0;
            if (!rogue)
            {
                foreach (var id in selected)
                {
                    var unit = state.Units.FirstOrDefault(unit => unit.Id == id);
                    if (unit.Id == Guid.Empty || !catalog.TryUnit(state, unit, false, out var profile) ||
                        profile.Profile.Kind == UnitKind.ConventionalInfantry)
                        return "Select BattleMechs, vehicles or battle armor for lawful discharge.";
                    halfUnits += ForceScaleDefinition.UnitCapacity(profile.Profile);
                }
                if (halfUnits > 4) return "Lawful discharge grants up to two unit equivalents.";
            }
            string previous = state.AllegianceFactionId;
            string company = LocalUnitDatabase.MercenaryFactionKey;
            project.SetCareer(CampaignCareer.Mercenary, company);
            if (rogue)
            {
                service.BannedEmployers = service.BannedEmployers.Append(previous).Distinct(StringComparer.Ordinal).ToArray();
                project.ChangeReputation(-3, previous, -3);
            }
            var units = rogue ? state.Units : state.Units.Where(unit => selected.Contains(unit.Id)).ToArray();
            var pilots = units.Select(unit => unit.PilotId).Append(state.CommanderId).ToHashSet();
            if (!rogue)
            {
                service.FormerUnits = service.FormerUnits.Concat(state.Units.Where(unit => !selected.Contains(unit.Id))).ToArray();
                service.FormerPilots = service.FormerPilots.Concat(state.Pilots.Where(pilot => !pilots.Contains(pilot.Id))).ToArray();
                service.Discharge = state.Month;
                service.LastUnitWindow = service.LastPilotWindow = 0;
            }
            project.SetRoster(units, state.Pilots.Where(pilot => rogue || pilots.Contains(pilot.Id))
                .Select(pilot => WithAllegiance(pilot, company)).ToArray());
            project.Record("departure", rogue ? "Left regular service without discharge" : "Completed lawful discharge", previous);
            return null;
        });

        internal ICampaignMonthlyRule RepurchaseFormer(Guid id, bool isPilot) => CampaignMilitary.Action((project, state, service) =>
        {
            if (state.Career != CampaignCareer.Mercenary || service.Discharge == 0 || CampaignEconomy.Read(state).Debt != 0)
                return "Former-command purchases require an eligible mercenary company with no Warchest Debt.";
            int window = ((state.Month / 100 - service.Discharge / 100) * 12 + state.Month % 100 - service.Discharge % 100) / 3;
            if (window <= 0 || window <= (isPilot ? service.LastPilotWindow : service.LastUnitWindow))
                return "The former command releases one unit and one pilot per three-month window.";
            if (isPilot)
            {
                var pilot = service.FormerPilots.FirstOrDefault(pilot => pilot.Id == id);
                if (pilot.Id == Guid.Empty || state.Pilots.Any(pilot => pilot.Id == id) ||
                    CampaignPersonnel.Read(state).Find(id) is { Dead: true } or { Captured: true })
                    return "This former pilot is unavailable.";
                const long price = 1_500_000;
                if (state.Treasury < price) return "Available cash cannot cover recruitment.";
                project.SetRoster(state.Units, state.Pilots.Append(WithAllegiance(pilot, state.AllegianceFactionId)).ToArray());
                project.Post("former-pilot", "Recruited former service pilot", -price, id.ToString("N"));
                service.FormerPilots = service.FormerPilots.Where(row => row.Id != id).ToArray();
                service.LastPilotWindow = window;
            }
            else
            {
                var unit = service.FormerUnits.FirstOrDefault(unit => unit.Id == id);
                if (unit.Id == Guid.Empty || state.Units.Any(unit => unit.Id == id) ||
                    !catalog.TryUnit(state, unit, false, out _) || economy.ContractPrice(unit.VariantId) is not long price)
                    return "This former unit is unavailable or historically ineligible.";
                if (state.Treasury < price) return "Available cash cannot cover ownership transfer.";
                unit.PilotId = null;
                project.SetRoster(state.Units.Append(unit).ToArray(), state.Pilots);
                project.Post("former-equipment", "Repurchased former service equipment", -price, id.ToString("N"));
                service.FormerUnits = service.FormerUnits.Where(row => row.Id != id).ToArray();
                service.LastUnitWindow = window;
            }
            return null;
        });

        private static CampaignPilot WithAllegiance(CampaignPilot pilot, string faction)
        {
            pilot.AllegianceFactionId = faction;
            return pilot;
        }
    }
}
