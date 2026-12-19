using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    public sealed class HeatRiskWeights
    {
        public float accuracy = .62f, groundMove = 1.10f, groundTmm = .72f, escape = .75f, shutdown = 6.0f;
        public float threat = .85f, aggression = .58f, defense = 1.45f, withdrawal = 1.25f;
        public float movementHorizon = .65f, repositionMargin = .12f;
        public int threats = 3;
    }

    internal static class HeatRiskAi
    {
        internal struct Incoming
        {
            internal double Damage, One, Two;
            internal double None => Math.Max(0, 1 - One - Two);

            internal void Add(AttackPreview attack, AttackMethod method)
            {
                if (!attack.Legal) return;
                if (!attack.HeatRating.Present)
                {
                    Damage += attack.Outcome(method).ExpectedDamage;
                    return;
                }
                Span<double> heat = stackalloc double[3];
                heat.Clear();
                Damage += WeaponOdds.Calculate(attack.WithAllocation(method), method, heatBins: heat).ExpectedDamage;
                double none = None * heat[0];
                One = None * heat[1] + One * heat[0];
                Two = Math.Max(0, 1 - none - One); // All heat beyond two uses the same capped outcome.
            }
        }

        internal readonly struct Forecast
        {
            internal readonly HeatStage Stage;
            internal readonly double Mean, Shutdown, Cost;
            internal Forecast(HeatStage stage, double mean, double shutdown, double cost) =>
                (Stage, Mean, Shutdown, Cost) = (stage, mean, shutdown, cost);
            public override string ToString() => FormattableString.Invariant(
                $"heat {(int)Stage} before external HT, mean {Mean:F2}, shutdown {Shutdown:P0}, risk cost {Cost:F2}");
        }

        internal readonly struct PositionRisk
        {
            private readonly UnitState unit;
            private readonly HeatRiskWeights weights;
            private readonly Incoming incoming;
            private readonly int escapeCost, coolMove;
            private readonly bool jumpExit;
            private readonly double riskScale;

            internal PositionRisk(UnitState unit, HeatRiskWeights weights, MovementPersonality personality, TacticalRole role,
                Incoming incoming, (int GroundCost, bool Jump) exits)
            {
                this.unit = unit;
                this.weights = weights;
                this.incoming = incoming;
                (escapeCost, jumpExit) = exits;
                coolMove = unit.GroundMoveAt(HeatStage.Cool);
                double health = Math.Max(1d, (double)unit.Readout.Armor + unit.Readout.Structure);
                double personalityScale = personality switch
                {
                    MovementPersonality.Aggressive => weights.aggression,
                    MovementPersonality.Defensive => weights.defense,
                    _ => 1
                };
                double roleScale = role switch
                {
                    TacticalRole.Brawler => .86,
                    TacticalRole.Support or TacticalRole.Transport => 1.12,
                    _ => 1
                };
                riskScale = personalityScale * roleScale * (unit.Withdrawing ? weights.withdrawal : 1) *
                    (1 + weights.threat * Math.Min(1.5, incoming.Damage / health));
            }

            internal Forecast Evaluate(BattleTurn turn, bool fired, int overheat = 0)
            {
                double mean = 0, shutdown = 0, cost = 0;
                var stage = turn.ForecastHeat(unit, fired, overheat, 0).Stage;
                for (int heat = 0; heat <= 2; heat++)
                {
                    double chance = heat == 0 ? incoming.None : heat == 1 ? incoming.One : incoming.Two;
                    if (chance <= 0) continue;
                    var outcome = heat == 0 ? stage : turn.ForecastHeat(unit, fired, overheat, heat).Stage;
                    mean += chance * (int)outcome;
                    if (outcome == HeatStage.Shutdown) shutdown += chance;
                    cost += chance * Cost(outcome);
                }
                return new Forecast(stage, mean, shutdown, cost * riskScale);
            }

            internal string Context => FormattableString.Invariant(
                $"incoming direct damage estimate {incoming.Damage:F2}, risk multiplier {riskScale:F2}, ground exit {(escapeCost == int.MaxValue ? "unknown" : escapeCost + " in")}, jump exit {(jumpExit ? "yes" : "not found")}");

            private double Cost(HeatStage heat)
            {
                if (heat == HeatStage.Shutdown) return weights.shutdown;
                int move = unit.GroundMoveAt(heat);
                double lostMove = Math.Max(0, coolMove - move) / (double)Math.Max(2, coolMove);
                int lostTmm = Math.Max(0, unit.GroundTmmAt(HeatStage.Cool) - unit.GroundTmmAt(heat));
                bool lostExit = !jumpExit && escapeCost != int.MaxValue && escapeCost <= coolMove && escapeCost > move;
                return weights.accuracy * (unit.WeaponAttackPenaltyAt(heat) - unit.WeaponAttackPenaltyAt(HeatStage.Cool)) +
                    (weights.groundMove * lostMove + weights.groundTmm * lostTmm) * (jumpExit ? .35 : 1) +
                    (lostExit ? weights.escape : 0);
            }
        }

        internal static Incoming CombatThreats(BattleTurn turn, UnitState unit, int limit, Func<UnitState, bool> visible)
        {
            var nearest = new List<UnitState>(limit + 1);
            foreach (var enemy in turn.Roster.AllUnits)
            {
                if (enemy.Team == unit.Team || !enemy.CanAttack || enemy.Definition.Profile == null ||
                    visible != null && !visible(enemy)) continue;
                int distance = unit.Position.Distance(enemy.Position);
                int index = nearest.FindIndex(other => distance < unit.Position.Distance(other.Position));
                if (index < 0) index = nearest.Count;
                if (index >= limit) continue;
                nearest.Insert(index, enemy);
                if (nearest.Count > limit) nearest.RemoveAt(limit);
            }
            var incoming = new Incoming();
            foreach (var enemy in nearest)
                incoming.Add(CombatGeometry.Preview(turn.Roster.Map, enemy, unit), turn.Method);
            return incoming;
        }

        // Estimate ordinary neighboring exits available to the next activation. A bridge, roof transition,
        // withdrawal goal or longer route still goes through MovementPlan when the real activation starts.
        internal static (int GroundCost, bool Jump) NearbyExits(UnitRoster roster, UnitState unit)
        {
            var map = roster.Map;
            var origin = unit.Position;
            var start = map[origin];
            var profile = unit.Definition.Profile;
            int cheapest = int.MaxValue;
            bool jump = false;
            bool groundAvailable = unit.BuildingPosition == BuildingPosition.Ground && !unit.OnBridgeDeck && !unit.SubmergedLevel.HasValue;
            bool canJump = unit.JumpMove >= 2 && unit.WaterDepthOn(start) == 0;
            for (int direction = 0; direction < 6; direction++)
            {
                var hex = origin.Neighbor((HexDirection)direction);
                if (!map.Contains(hex) || roster.TryGet(hex, out _) || map.BuildingAt(hex) is { Collapsed: false }) continue;
                var hazard = map.Environment?.At(hex) ?? EnvironmentalHex.None;
                if ((hazard & (EnvironmentalHex.Fire | EnvironmentalHex.CorrosivePool)) != 0) continue;
                var tile = map[hex];
                if (groundAvailable && map.HasBridgeClearance(hex, GroundMovement.Level(tile, profile), profile.Height) &&
                    GroundMovement.TryUnitCost(start, tile, unit, out int cost))
                    cheapest = Math.Min(cheapest, cost + (unit.HullDown ? unit.HullDownMovementCost : 0));
                if (canJump && !jump)
                    jump = CombatGeometry.CanJump(map, origin, hex, unit.JumpMove, profile,
                        originLevel: unit.LevelOn(start) - start.Elevation);
            }
            return (cheapest, jump);
        }
    }
}
