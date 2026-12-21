using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class AutomatedBattle
    {
        public Func<CombatReaction, (int Choice, int Roll)> CampaignEdgeDecision { get; set; }

        private bool Advance()
        {
            if (Turn.SupportSetupTeam is { } setup) return SetupSupport(setup);
            if (Turn.SupportDefender is { } defender) return DefendSupport(defender);
            if (Turn.PendingCommandChoice.HasValue) return Turn.RespondToCommandChoice(false);
            if (Turn.PendingCombatReaction is { } reaction)
            {
                if (!reaction.IsCampaignEdge) return Turn.RespondToCombatReaction(0, 0);
                var choice = Turn.AutomatesCampaignEdge(reaction.Unit) ? (reaction.AutomaticEdgeChoice, reaction.EligibleRolls?[0] ?? 0) :
                    CampaignEdgeDecision?.Invoke(reaction) ?? (0, 0);
                return Turn.RespondToCombatReaction(choice.Item1, choice.Item2);
            }
            var side = Turn.ActiveTeam ?? Team.Allied;
            var policy = policies[(int)side];
            switch (Turn.Phase)
            {
                case TurnPhase.Initiative: return Turn.RollInitiative();
                case TurnPhase.Movement: return Move(side, policy);
                case TurnPhase.Combat: return Attack(side, policy);
                case TurnPhase.End:
                    if (Turn.End == EndStep.Finish)
                        foreach (var unit in Turn.Roster.AllUnits)
                            policies[(int)unit.Team].Support.TryElectronicMode(Turn, unit, false, out _);
                    return Turn.AdvanceEnd();
                default: return false;
            }
        }

        private bool Move(Team side, Policy policy)
        {
            if (Turn.DismountCarrier != null && Turn.FollowingDismount == null)
            {
                if (!policy.Support.TryDisembark(Turn, out var notice)) return Turn.FinishUnloading();
                if (Diagnostics) Decision?.Invoke(notice);
                return true;
            }
            var unit = policy.Objectives == null ? MovementUtilityAi.NextMover(Turn.Roster, side) : policy.Objectives.NextMover();
            if (unit == null) return Turn.Remaining == 0 && Turn.AdvanceWithoutInput();
            var guide = policy.Objectives?.Guidance(unit);
            Hex origin = unit.Position;
            var order = policy.Movement.Choose(Turn.Roster, unit, personality(unit), Diagnostics, out var notes, guide: guide);
            if (order.Plan != null && !order.Plan.VerticalOnly && Turn.RequestMovementEdge(unit, order.Plan.Mode)) return true;
            if (notes != null) Decision?.Invoke(policy.Objectives == null ? notes : policy.Objectives.Reason(unit) + ". " + notes);
            bool accepted = order.Plan == null ? Turn.Hold(unit) :
                presentMovement != null ? presentMovement(unit, order) : CommitMovement(Turn, order);
            if (!accepted)
            {
                rejected++;
                accepted = order.Plan != null && Turn.Hold(unit);
            }
            if (accepted)
            {
                policy.Objectives?.RecordMovement(unit, origin, guide);
                if (!unit.Position.Equals(origin))
                {
                    if (lastMoves.TryGetValue(unit, out var prior) && Turn.Number - prior.Turn <= 2 &&
                        unit.Position.Equals(prior.Origin)) reversals++;
                    lastMoves[unit] = (origin, Turn.Number);
                }
            }
            return accepted;
        }

        internal static bool CommitMovement(BattleTurn turn, MovementUtilityAi.Order order)
        {
            if (order.MissionAction.HasValue) return turn.CommitMissionMove(order.Plan, order.MissionAction.Value, order.Facing);
            if (order.Carrier != null) return turn.Embark(order.Plan, order.Carrier, order.Bay);
            if (order.Contact != null) return order.Plan.CommitAttackApproach(order.Approach, order.Contact);
            return order.Plan.Confirm(order.Facing);
        }

        private bool Attack(Team side, Policy policy)
        {
            policy.Prepare(Turn.Number);
            var objectives = policy.Objectives;
            if (objectives != null && objectives.TryScan(out _, out var scan))
            {
                if (Diagnostics) Decision?.Invoke(scan);
                return true;
            }
            foreach (var actor in Turn.Roster.AllUnits)
            {
                if (actor.Team != side || !Turn.CanTag(actor) || !policy.Tag.Add(actor)) continue;
                var paint = policy.Support.ChooseSupport(Turn, actor, personality(actor), Diagnostics,
                    out var notes, designationOnly: true);
                if (!SupportCommit(paint, notes)) continue;
                return true;
            }
            var homing = policy.Support.ChooseHoming(Turn, side);
            if (SupportCommit(homing, Diagnostics ? homing.ToString() : null)) return true;

            foreach (var actor in Turn.Roster.AllUnits)
            {
                if (actor.Team != side || !Turn.CanUseSupplemental(actor) ||
                    actor.Definition.Artillery.Count == 0 && !Turn.CanNarc(actor) || !policy.Supplemental.Add(actor)) continue;
                var support = policy.Support.ChooseSupport(Turn, actor, personality(actor), Diagnostics, out var notes,
                    protectedSite: objectives == null ? null : objectives.ProtectsSite);
                if (!SupportCommit(support, notes)) continue;
                if (support.Shot.Homing && support.Shot.FlightTurns == 0) policy.Tag.Clear();
                return true;
            }
            var shooter = objectives == null ? CombatUtilityAi.NextAttacker(Turn, side) : objectives.NextAttacker();
            if (shooter == null)
            {
                if (TryBsp(side, objectives)) return true;
                return Turn.FinishCombatSide(side);
            }
            var order = policy.Combat.Choose(Turn, shooter, personality(shooter), Diagnostics, out var decision,
                objectivePriority: objectives == null ? null : target => objectives.AttackPriority(shooter, target));
            if (objectives != null && objectives.TryStructureAttack(shooter, order.Utility))
            {
                if (Diagnostics) Decision?.Invoke(objectives.Reason(shooter) + " · structure attack");
                return true;
            }
            if (decision != null) Decision?.Invoke(objectives == null ? decision : objectives.Reason(shooter) + ". " + decision);
            if (order.Commit(Turn, shooter)) return true;
            rejected++;
            return Turn.SkipAttack(shooter);
        }

        private bool SupportCommit(CombinedArmsAi.SupportOrder order, string notes)
        {
            if (order.Kind == CombinedArmsAi.SupportKind.None) return false;
            if (!order.Commit(Turn)) { rejected++; return false; }
            if (notes != null) Decision?.Invoke(notes);
            return true;
        }

        private bool SetupSupport(Team side)
        {
            // Place configured mines on legal hexes toward the center of the home sector.
            foreach (var kind in new[] { BattlefieldSupport.HeavyMines, BattlefieldSupport.MediumMines, BattlefieldSupport.LightMines })
            {
                if (Turn.SupportCount(side, kind) == 0) continue;
                var map = Turn.Roster.Map;
                var edge = Turn.Mission?.Definition.Home(side) ?? (side == Team.Allied ? HomeEdge.LowRow : HomeEdge.HighRow);
                var zone = new MissionDeployment(edge, 0, 5);
                foreach (var hex in MissionBattle.DeploymentCells(map, zone).Reverse())
                    if (!Turn.Roster.TryGet(hex, out _) && Turn.CanPlaceSupportMinefield(side, kind, hex))
                        return Turn.PlaceSupportMinefield(side, kind, hex);
                return Turn.RefundSupport(side, kind);
            }
            return Turn.CompleteSupportSetup(side);
        }

        private bool DefendSupport(Team side)
        {
            BattlefieldSupport? chosen = null;
            int minimum = int.MaxValue;
            foreach (var cover in new[] { BattlefieldSupport.LightAirCover, BattlefieldSupport.HeavyAirCover })
            {
                if (!Turn.CanRespondWith(side, cover)) continue;
                int number = SupportRules.AirCoverNumber(cover, Turn.IncomingSupport.Value.Kind);
                if (number >= minimum) continue;
                minimum = number; chosen = cover;
            }
            return Turn.RespondToSupport(side, chosen);
        }

        private bool TryBsp(Team side, MissionCoordinator objectives)
        {
            double best = 0.25;
            SupportPreview chosen = default;
            for (var kind = BattlefieldSupport.LightStrike; kind <= BattlefieldSupport.LongTom; kind++)
            {
                if (Turn.SupportCount(side, kind) == 0 || SupportRules.Profile(kind).Target == SupportTarget.Reaction) continue;
                foreach (var target in Turn.Roster.Units)
                {
                    if (target.Team == side || target.IsDestroyed) continue;
                    var profile = SupportRules.Profile(kind);
                    if (profile.Target == SupportTarget.Lane)
                    {
                        for (int d = 0; d < 6; d++)
                        {
                            var heading = (HexDirection)d;
                            var start = SupportRules.Offset(target.Position, (HexDirection)((d + 3) % 6), 2);
                            var end = SupportRules.Offset(start, heading, 4);
                            Assess(Turn.PreviewSupport(side, kind, start, laneEnd: end));
                        }
                    }
                    else Assess(Turn.PreviewSupport(side, kind, target.Position, target));
                }
            }
            return best > 0.25 && Turn.DeclareSupport(side, chosen.Kind, chosen.Point, chosen.Target, chosen.LaneEnd);

            void Assess(SupportPreview shot)
            {
                if (!shot.Legal) return;
                var profile = shot.Profile;
                double points = 0;
                foreach (var unit in Turn.Roster.Units)
                {
                    if (unit.IsDestroyed) continue;
                    int distance = shot.Point.Distance(unit.Position);
                    int damage;
                    if (profile.Target == SupportTarget.Unit) damage = unit == shot.Target ? profile.Damage : 0;
                    else if (profile.Target == SupportTarget.Lane)
                        damage = shot.LaneEnd is { } end && distance + unit.Position.Distance(end) == 4 ? profile.Damage : 0;
                    else damage = distance < profile.Radius ? profile.Damage : distance == profile.Radius ? profile.Fringe : 0;
                    points += (unit.Team == side ? -2.5 : 1) * damage;
                }
                if (profile.Target != SupportTarget.Unit && objectives?.ProtectsSite(shot.Point) == true)
                    points -= 2.5 * profile.Damage;
                double utility = points * shot.HitChance;
                if (utility <= best) return;
                best = utility; chosen = shot;
            }
        }
    }
}
