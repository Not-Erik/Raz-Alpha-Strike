using System;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class CampaignContractsView
    {
        private readonly CampaignFileStore store;
        private readonly LocalUnitDatabase units;
        private readonly CampaignPersonnel personnel;
        private readonly Func<CampaignBattleWorkspace, ArmyBattleSetup, bool, string> launch;
        private readonly Func<ArmyBuilderView.RuleState> battleRules;
        private CampaignBattleWorkspace workspace;
        private CampaignBattlePlan briefing;
        private CampaignBattleReport report;
        private bool checkpoint;
        private int homeShift, terrainChoice;
        private BattlefieldSupport strike = BattlefieldSupport.LightStrike;
        private Guid? mvp;
        private long investment;

        private void Followup(RectTransform content, CampaignState state, CampaignContract contract)
        {
            foreach (var track in contract.Tracks)
            {
                if (CampaignContracts.ProcurementOpen(state, contract, track))
                {
                    if (track.Procurement == null)
                        Button(content, $"Employer purchase · {track.ProcurementRolls} {(track.ProcurementRolls == 1 ? "roll" : "rolls")}",
                            () => Review(rules.RollProcurement(contract.Offer.Id, track.Id), conceal: true));
                    else for (int index = 0; index < track.Procurement.Length; index++)
                    {
                        int slot = index;
                        var item = track.Procurement[slot];
                        string dice = $"Roll {slot + 1}: {item.Table}/{item.Row}";
                        if (item.Variant == null) Line(content, dice + " · No eligible result");
                        else
                        {
                            string label = $"{dice} · {economy.UnitName(item.Variant)} · {(item.Adapted ? "Era catalog" : "Purchase table")}";
                            if (item.Purchased) Line(content, label + " · Purchased");
                            else Button(content, $"{label} · {rules.ProcurementPrice(state, item.Variant):N0} C-Bills", () =>
                                Review(rules.BuyProcurement(contract.Offer.Id, track.Id, slot)));
                        }
                    }
                }
                foreach (var liability in track.HireLiabilities.Where(item => !item.Replacement.HasValue))
                {
                    Line(content, "Replace hired equipment · " + economy.UnitName(liability.Variant));
                    foreach (var replacement in rules.HireReplacements(state, liability))
                        Button(content, "Transfer reserve · " + economy.UnitName(replacement.VariantId), () =>
                            Review(rules.ReplaceHire(contract.Offer.Id, track.Id, liability.LostUnit, replacement.Id)));
                }
            }
            foreach (var record in CampaignPersonnel.Read(state).Records.Where(x => x.HireContract == contract.Offer.Id && x.Temporary))
            {
                if (record.HireUnit is Guid equipment && CampaignWorkshop.TrackCondition(state, equipment) is { Lost: false } condition &&
                    condition.Damage != CampaignRepairLevel.Fit)
                {
                    if (condition.Job != null) Line(content, "Hired equipment repair in progress");
                    else Button(content, "Review hired equipment repair · " + economy.UnitName(condition.Variant), () => Review(rules.RepairHire(equipment)));
                }
                if (record is not { Wounds: > 0, Dead: false, Departed: false }) continue;
                string name = state.Pilots.FirstOrDefault(pilot => pilot.Id == record.PilotId).Name;
                if (record.WoundTrack is string woundTrack && contract.Tracks.Any(track => track.Id == woundTrack && track.Month == state.Month) &&
                    !record.Service.Any(entry => entry.Event == "Between-track treatment" && entry.Reference == woundTrack) &&
                    (record.RecoveryMonth != state.Month || record.HealedThisMonth < 2))
                    Button(content, $"Review treatment · {name} · {record.Wounds} wounds", () => Review(rules.TreatHire(record.PilotId, woundTrack)));
                Button(content, $"Monthly treatment · {name} · {(record.MonthlyRecovery ? "On" : "Off")}", () =>
                    Review(rules.PlanHireRecovery(record.PilotId)));
            }
        }

        private void BattleActions(RectTransform content, CampaignState state, CampaignContract contract, ContractTrack track)
        {
            if (store == null || units == null || launch == null || battleRules == null) return;
            if (workspace?.Track != track.Id)
            {
                workspace = new CampaignBattleWorkspace(store, state, track, atlas);
                briefing = null;
                var saved = workspace.Load();
                report = workspace.Result(saved);
                checkpoint = saved != null && report == null;
                homeShift = 0;
                terrainChoice = 0;
                strike = BattlefieldSupport.LightStrike;
                investment = 0;
                mvp = null;
            }
            if (report != null) { Results(content, state, track); return; }
            if (checkpoint)
            {
                Line(content, "There is a saved tactical checkpoint for this track.");
                Button(content, "Resume campaign battle", () => Launch(false));
                Button(content, "Auto-resolve from checkpoint", () => Launch(true));
                return;
            }
            if (briefing == null)
            {
                Button(content, "Prepare mission briefing", () => BuildBriefing(state, contract, track));
                return;
            }

            Line(content, $"{briefing.Site} · {briefing.Conditions} · {briefing.Setup.Mission.TurnLimit} turns");
            Line(content, $"Deployment: {ForceScaleDefinition.DisplayCapacity(briefing.Setup.Force(Team.Allied).Units.Sum(unit => ForceScaleDefinition.UnitCapacity(unit.Profile)))} capacity · " +
                $"{briefing.Setup.Force(Team.Allied).SupportBudget} BSP · Seed {track.Seed}");
            foreach (var objective in briefing.Setup.Mission.Objectives.Where(item => item.Side == Team.Allied && !item.Hidden))
                Line(content, $"{objective.Vp} VP · {objective.Name}" + (objective.Deadline == 0 ? "" : $" · Turn {objective.Deadline}"));
            foreach (var unit in briefing.Placement.Where(entry => entry.Side == Team.Allied))
            {
                var (column, rank) = unit.Hex.ToOffset();
                Line(content, $"{unit.Unit.DisplayName} · {unit.Deployment.Edge} · ({column}, {rank}) · turn {unit.Deployment.Turn}");
            }
            foreach (var warning in briefing.Warnings.Where(line => line.StartsWith("Allied", StringComparison.Ordinal))) Line(content, warning);
            if (track.CommandRoll == 1)
            {
                Line(content, $"Terrain adjustment · {track.TerrainPieces} pieces, up to {track.TerrainShift / 2} hexes each · {briefing.Relocated} moved");
                if (track.TerrainShift >= 2)
                    Button(content, terrainChoice == 0 ? "Try terrain relocation" : $"Terrain layout {terrainChoice}/4 · Change", () =>
                    { terrainChoice = (terrainChoice + 1) % 5; BuildBriefing(state, contract, track); });
            }
            if (track.CommandRoll == 6)
                Button(content, $"Home edge · {briefing.Setup.Mission.Home(Team.Allied)}", () =>
                { homeShift = homeShift == 1 ? -1 : homeShift + 1; BuildBriefing(state, contract, track); });
            if (track.CommandRoll == 13 && battleRules().Support != false)
                Button(content, $"Free Strike selection · {strike}", () =>
                { strike = strike == BattlefieldSupport.LightStrike ? BattlefieldSupport.HeavyStrike : BattlefieldSupport.LightStrike; BuildBriefing(state, contract, track); });
            Button(content, "Deploy manually", () => Launch(false));
            Button(content, "Auto-resolve track", () => Launch(true));
        }

        private void BuildBriefing(CampaignState state, CampaignContract contract, ContractTrack track)
        {
            try
            {
                briefing = CampaignBattlePlan.Create(state, contract, track, units, atlas, personnel, battleRules(), homeShift, strike, terrainChoice);
                message = null;
            }
            catch (Exception issue) when (ArmyLibrary.FileError(issue) || issue is InvalidOperationException)
            {
                message = issue.Message;
                briefing = null;
            }
            Draw();
        }

        private void Launch(bool auto)
        {
            string issue = launch(workspace, briefing?.Setup, auto);
            if (issue == null) return;
            message = issue;
            Draw();
        }

        private void Results(RectTransform content, CampaignState before, ContractTrack track)
        {
            var neutral = session.PreviewAction(rules.Settle(report.ForSettlement(before)));
            var after = neutral.Snapshot();
            Line(content, $"{report.Conclusion} · Turn {report.Turns} · {report.Vp}–{report.EnemyVp} VP");
            foreach (var objective in report.Scoring) Line(content, objective);
            foreach (var unit in report.Roster)
                Line(content, $"{unit.Name} · {(unit.Deployed ? unit.Departure == MissionDeparture.None ? "Returned" : unit.Departure.ToString() : "Reserve")} · " +
                    $"Armor −{unit.Condition.Armor} · Structure −{unit.Condition.Structure}" + (unit.EdgeSpent > 0 ? $" · Edge spent {unit.EdgeSpent}" : ""));
            Line(content, $"{report.Salvage.Length} potential salvage entries carried into the contract record.");
            if (!neutral.CanConfirm)
            {
                foreach (var issue in neutral.Blockers) Line(content, issue);
                return;
            }
            var pay = neutral.Events.Where(entry => entry.Label == "Track combat pay").Sum(entry => entry.Amount);
            Line(content, $"Combat pay · {pay:N0} C-Bills");
            long available = Math.Min(pay, track.Scale * 2_000_000L);
            var opening = CampaignPersonnel.Read(before);
            var predicted = CampaignPersonnel.Read(after);
            var crew = report.Roster.Where(unit => unit.Deployed && unit.Departure != MissionDeparture.Captured && opening.Find(unit.Pilot)?.Temporary != true &&
                track.Detachments.All(group => group.Pilot != unit.Pilot) &&
                predicted.Find(unit.Pilot)?.Dead != true).ToArray();
            if (available > 0 && crew.Length != 0)
                Button(content, $"Allocate to Skill training · {investment:N0} C-Bills", () =>
                { investment = investment >= available ? 0 : Math.Min(available, investment + 250_000); Draw(); });
            foreach (var unit in crew)
            {
                string label = before.Pilots.FirstOrDefault(pilot => pilot.Id == unit.Pilot).Name;
                Button(content, $"{(mvp == unit.Pilot ? "✓ " : "")}MVP · {label}", () => { mvp = mvp == unit.Pilot ? null : unit.Pilot; Draw(); });
            }
            Button(content, "Review campaign settlement", () => Review(rules.Settle(report.ForSettlement(before, after, investment, mvp))));
        }
    }
}
