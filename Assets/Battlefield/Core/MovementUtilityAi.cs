using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace AlphaStrike.Battlefield
{
    public enum TacticalRole { Brawler, Sniper, Scout, Support, Transport, Generalist }
    public enum MovementPersonality { Aggressive, Balanced, Defensive }

    [Serializable]
    public sealed class MovementAiWeights
    {
        public float offense = 2.8f, exposure = 1.9f, range = 0.48f, mobility = 0.32f;
        public float cover = 0.24f, elevation = 0.14f, hazards = 1.15f, cost = 0.024f;
        public int destinationsPerMode = 8, threats = 3;
    }

    public sealed class MovementUtilityAi
    {
        private static readonly MovementMode[] Modes =
            { MovementMode.Ground, MovementMode.Jump, MovementMode.Sprint, MovementMode.Swim };

        public readonly struct Order
        {
            public readonly MovementPlan Plan;
            public readonly HexDirection Facing;
            internal Order(MovementPlan plan, HexDirection facing) { Plan = plan; Facing = facing; }
        }

        private readonly struct Destination
        {
            internal readonly Hex Hex;
            internal readonly int? Level;
            internal readonly double Estimate;
            internal Destination(Hex hex, int? level, double estimate) { Hex = hex; Level = level; Estimate = estimate; }
        }

        private readonly struct Score
        {
            internal readonly double Fire, Exposure, Range, Mobility, Cover, Height, Risk, Cost, HeatCost;
            private readonly HeatRiskAi.Forecast? fireHeat, coolHeat;
            internal double Total => Fire - Exposure + Range + Mobility + Cover + Height - Risk - Cost - HeatCost;
            internal Score(double fire, double exposure, double range, double mobility, double cover, double height, double risk,
                double cost, double heatCost, HeatRiskAi.Forecast? fireHeat, HeatRiskAi.Forecast? coolHeat)
            {
                Fire = fire; Exposure = exposure; Range = range; Mobility = mobility; Cover = cover; Height = height;
                Risk = risk; Cost = cost; HeatCost = heatCost; this.fireHeat = fireHeat; this.coolHeat = coolHeat;
            }
            public override string ToString() => FormattableString.Invariant(
                $"{Total:F2} (fire {Fire:F2}, exposure −{Exposure:F2}, range {Range:F2}, TMM {Mobility:F2}, cover {Cover:F2}, elevation {Height:F2}, hazards −{Risk:F2}, cost −{Cost:F2}, heat −{HeatCost:F2})") +
                (coolHeat.HasValue ? $", cool: {coolHeat.Value}" : "") +
                (fireHeat.HasValue ? $", fire OV 0: {fireHeat.Value}" : "");
        }

        private readonly MovementAiWeights weights;
        private readonly HeatRiskWeights heatWeights;
        public MovementUtilityAi(MovementAiWeights weights = null, HeatRiskWeights heatWeights = null)
        {
            this.weights = weights ?? new MovementAiWeights();
            this.heatWeights = heatWeights ?? new HeatRiskWeights();
        }

        public static TacticalRole InferRole(UnitDefinition definition)
        {
            var profile = definition.Profile;
            if (definition.Transport.Infantry > 0 || definition.Transport.Mechs > 0)
                return TacticalRole.Transport;
            if (definition.Artillery.Count > 0 || profile?.HasAnyAbility("IF", "C3M", "TAG", "ECM", "AECM") == true)
                return TacticalRole.Support;
            var shortDamage = definition.PrintedWeaponDamage(WeaponRange.Short);
            var medium = definition.PrintedWeaponDamage(WeaponRange.Medium);
            var longDamage = definition.PrintedWeaponDamage(WeaponRange.Long);
            if (definition.GroundMove >= 14 || profile?.HasAnyAbility("PRB", "BH", "LPRB") == true) return TacticalRole.Scout;
            if (longDamage.Points > 0 && longDamage.Points >= medium.Points && longDamage.Points + 1 >= shortDamage.Points)
                return TacticalRole.Sniper;
            if (shortDamage.Points >= 2 && (shortDamage.Points > medium.Points || !longDamage.Present || profile?.HasAbility("MEL") == true))
                return TacticalRole.Brawler;
            return TacticalRole.Generalist;
        }

        public static UnitState NextMover(UnitRoster roster, Team team)
        {
            foreach (var unit in roster.AllUnits)
                if (unit.Team == team && roster.Turn?.CanMove(unit) == true) return unit;
            return null;
        }

        public Order Choose(UnitRoster roster, UnitState unit, MovementPersonality personality, bool log,
            out string decision, Func<UnitState, bool> visible = null)
        {
            decision = null;
            var turn = roster.Turn;
            if (turn?.CanMove(unit) != true) return default;

            var timer = Stopwatch.StartNew();
            var map = roster.Map;
            var role = InferRole(unit.Definition);
            var (attackBias, safetyBias) = personality switch
            {
                MovementPersonality.Aggressive => (1.35, 0.75),
                MovementPersonality.Defensive => (0.80, 1.35),
                _ => (1.0, 1.0)
            };
            int preferredRange = role switch
            {
                TacticalRole.Brawler => 3, TacticalRole.Sniper => 14, TacticalRole.Scout => 5,
                TacticalRole.Support => 10, TacticalRole.Transport => 8, _ => 6
            };
            var enemies = new List<UnitState>();
            foreach (var other in roster.AllUnits)
                if (other.Team != unit.Team && other.Carrier == null && !other.IsDestroyed && !other.Withdrawn &&
                    (visible == null || visible(other))) enemies.Add(other);
            int threatLimit = Math.Clamp(weights.threats, 1, 6);
            int destinationLimit = Math.Clamp(weights.destinationsPerMode, 1, 20);
            var positionCache = new Dictionary<Hex, (UnitState[] Threats, double Range)>();
            var exits = unit.TracksHeat ? new Dictionary<(Hex, int, BuildingPosition, bool), (int GroundCost, bool Jump)>() : null;
            var shortlist = new List<Destination>(destinationLimit + 1);
            var surfaceLevels = new List<int?>();
            var rejected = log ? new List<(string Destination, string Move, Score Score, double Rank)>() : null;
            var modeNotes = log ? new StringBuilder() : null;
            var bestScore = ScoreAt(unit.ProjectMovement(null, unit.Facing), HexRisk(unit.Position, MovementMode.Standstill,
                unit.OnBridgeDeck || unit.Airborne), 0);
            var bestRank = unit.Withdrawing ? double.NegativeInfinity : bestScore.Total;
            string bestLabel = "Hold";
            string bestKey = bestLabel;
            MovementPlan bestPlan = null;
            Destination bestDestination = default;
            HexDirection bestFacing = unit.Facing;
            int evaluated = 0;
            if (double.IsFinite(bestRank)) Remember(bestKey, bestLabel, bestScore, bestRank);

            foreach (var mode in Modes)
            {
                var plan = roster.BeginMovement(unit, mode);
                if (plan == null) { modeNotes?.Append($" {mode} unavailable."); continue; }
                EvaluatePlan(plan);
            }
            if (unit.Definition.Profile?.IsInfantry == true && !unit.Withdrawing && !unit.IsInteriorInfantry &&
                map.Buildings.Count > 0 && roster.BeginMovement(unit) is { } interior && interior.SetBuildingEntry(true))
                EvaluatePlan(interior);
            if (unit.Definition.Profile?.IsVtol == true && !unit.Withdrawing &&
                roster.BeginMovement(unit, MovementMode.Ground, verticalOnly: true) is { } vertical)
                EvaluatePlan(vertical);

            if (bestPlan != null && !(bestPlan.RetreatGoal.HasValue
                ? bestPlan.LockDestination() && bestPlan.CanCommit(bestPlan.Destination)
                : Lock(bestPlan, bestDestination))) bestPlan = null;
            timer.Stop();
            if (log)
            {
                string alternatives = string.Join("; ", rejected.FindAll(entry => entry.Destination != bestKey)
                    .ConvertAll(entry => $"{entry.Move}: {entry.Score}"));
                decision = FormattableString.Invariant(
                    $"AI {unit.Definition.DisplayName} [{role}, {personality}]: {bestLabel} · {bestScore}; {evaluated} evaluations in {timer.Elapsed.TotalMilliseconds:F2} ms.") +
                    (alternatives.Length > 0 ? $" Alternatives: {alternatives}." : "") + modeNotes;
            }
            return new Order(bestPlan, bestFacing);

            void EvaluatePlan(MovementPlan plan)
            {
                shortlist.Clear();
                bool retreating = plan.RetreatGoal.HasValue;
                if (plan.RetreatGoal is { } retreat)
                    shortlist.Add(new Destination(retreat, plan.FlightDestination?.Altitude ?? plan.PreviewSurfaceElevation(retreat), 0));
                else if (plan.VerticalOnly) Gather(unit.Position);
                else
                {
                    if (unit.IsInteriorInfantry && !plan.SetBuildingEntry(false)) return;
                    if (plan.Mode == MovementMode.Ground && !plan.IsFlight && !unit.IsInteriorInfantry && plan.BuildingEntry != true)
                        Gather(unit.Position);
                    for (int row = 0; row < map.Height; row++)
                    for (int column = 0; column < map.Width; column++)
                    {
                        var hex = Hex.FromOffset(column, row);
                        if (!hex.Equals(unit.Position)) Gather(hex);
                    }
                }

                int invalid = 0;
                foreach (var candidate in shortlist)
                {
                    if (!(retreating ? plan.LockDestination() && plan.CanCommit(plan.Destination) : Lock(plan, candidate)))
                    {
                        if (!retreating) Reset(plan);
                        invalid++;
                        continue;
                    }
                    var arrival = plan.ArrivalFacing();
                    double risk = RouteRisk(plan);
                    string label = log ? $"{plan.Mode}{(plan.VerticalOnly ? " vertical" : "")} {candidate.Hex.ToOffset()} / {candidate.Level?.ToString() ?? "surface"}" : null;
                    int facingCount = unit.Definition.Profile?.HasFacing == false ? 1 : 6;
                    for (int offset = 0; offset < facingCount; offset++)
                    {
                        var facing = (HexDirection)(((int)arrival + offset) % 6);
                        var score = ScoreAt(unit.ProjectMovement(plan, facing), risk, plan.LockedCost);
                        double rank = retreating ? turn.MovementAiRetreatRank(unit, plan, score.Total) : score.Total;
                        if (!retreating && !candidate.Hex.Equals(unit.Position) && unit.Readout.Heat != HeatStage.Cool)
                            rank -= heatWeights.repositionMargin;
                        evaluated++;
                        string move = log ? $"{label} / {facing}" : null;
                        Remember(label, move, score, rank);
                        if (rank <= bestRank) continue;
                        bestRank = rank;
                        bestScore = score;
                        bestPlan = plan;
                        bestDestination = candidate;
                        bestFacing = facing;
                        bestKey = label;
                        bestLabel = move;
                    }
                    if (retreating) { if (plan.ChoosingFacing) plan.Undo(); }
                    else Reset(plan);
                }
                modeNotes?.Append($" {plan.Mode}{(plan.VerticalOnly ? " vertical" : "")}: {shortlist.Count} shortlisted, {invalid} rejected by movement validation.");

                void Gather(Hex hex)
                {
                    if (plan.IsFlight)
                    {
                        var tile = map[hex];
                        int low = (int)Math.Clamp(VtolRoutes.Clearance(tile) + 1, int.MinValue, int.MaxValue);
                        int current = unit.Altitude ?? VtolRoutes.Surface(map[unit.Position]);
                        AddFlight(null);
                        AddFlight(low);
                        if (current > low) AddFlight(current);
                        if (current + 1 > low) AddFlight(current + 1);
                        if (current - 1 > low) AddFlight(current - 1);
                        return;

                        void AddFlight(int? level)
                        {
                            if (plan.SetFlightAltitude(level) && plan.IsReachable(hex) &&
                                (!hex.Equals(unit.Position) || !plan.MatchesDestination(hex))) Add(hex, level);
                        }
                    }
                    if (plan.BuildingEntry == true)
                    {
                        if (plan.IsReachable(hex)) Add(hex, map.InteriorLevel(hex));
                    }
                    else if (plan.HasElevatedRouting && (map.HasStructureAt(hex) || plan.IsSwimming))
                    {
                        plan.CollectDestinationElevations(hex, surfaceLevels);
                        foreach (var level in surfaceLevels) Add(hex, level);
                    }
                    else if (plan.IsReachable(hex)) Add(hex, null);
                }

                void Add(Hex hex, int? level)
                {
                    var tile = map[hex];
                    if (plan.IsFlight && !level.HasValue && plan.IsUnsafeFlightLanding(hex)) return;
                    double estimate = Info(hex).Range + (level ?? tile.SurfaceElevation) * 0.08 -
                        unit.Position.Distance(hex) * 0.035;
                    if (!plan.IsFlight || !level.HasValue)
                        estimate += Vegetation(tile) * 0.20 - HexRisk(hex, plan.Mode, level.HasValue && !plan.IsSwimming) * 0.44;
                    if (shortlist.Count == destinationLimit && estimate <= shortlist[^1].Estimate) return;
                    int index = shortlist.FindIndex(entry => estimate > entry.Estimate);
                    if (index < 0) index = shortlist.Count;
                    shortlist.Insert(index, new Destination(hex, level, estimate));
                    if (shortlist.Count > destinationLimit) shortlist.RemoveAt(destinationLimit);
                }
            }

            (UnitState[] Threats, double Range) Info(Hex hex)
            {
                if (positionCache.TryGetValue(hex, out var entry)) return entry;
                var nearest = new UnitState[Math.Min(threatLimit, enemies.Count)];
                for (int i = 0; i < enemies.Count && nearest.Length > 0; i++)
                {
                    var enemy = enemies[i];
                    int distance = hex.Distance(enemy.Position);
                    for (int slot = 0; slot < nearest.Length; slot++)
                    {
                        if (nearest[slot] != null && distance >= hex.Distance(nearest[slot].Position)) continue;
                        for (int move = nearest.Length - 1; move > slot; move--) nearest[move] = nearest[move - 1];
                        nearest[slot] = enemy;
                        break;
                    }
                }
                double range = nearest.Length == 0 ? 0 : -Math.Abs(hex.Distance(nearest[0].Position) - preferredRange) * weights.range;
                return positionCache[hex] = (nearest, range);
            }

            Score ScoreAt(UnitState projected, double risk, int cost)
            {
                double fire = 0, exposure = 0, cover = 0;
                var incomingHeat = new HeatRiskAi.Incoming();
                var (targets, range) = Info(projected.Position);
                foreach (var enemy in targets)
                {
                    var outgoing = CombatGeometry.Preview(map, projected, enemy);
                    fire = Math.Max(fire, outgoing.Outcome(turn.Method).ExpectedDamage);
                    var incoming = CombatGeometry.Preview(map, enemy, projected);
                    if (projected.TracksHeat) incomingHeat.Add(incoming, turn.Method);
                    else exposure += incoming.Outcome(turn.Method).ExpectedDamage;
                    cover += incoming.Cover + incoming.Woods + incoming.Water;
                }
                double height = projected.LevelOn(map[projected.Position]) - unit.LevelOn(map[unit.Position]);
                double fireUtility = fire * weights.offense * attackBias, heatCost = 0;
                HeatRiskAi.Forecast? fireHeat = null, coolHeat = null;
                if (projected.TracksHeat)
                {
                    exposure = incomingHeat.Damage;
                    // Facing changes reuse the same local exit estimate at a given position and elevation.
                    var key = (projected.Position, projected.LevelOn(map[projected.Position]), projected.BuildingPosition, projected.HullDown);
                    if (!exits.TryGetValue(key, out var escape))
                        exits.Add(key, escape = HeatRiskAi.NearbyExits(roster, projected));
                    var context = new HeatRiskAi.PositionRisk(projected, heatWeights, personality, role, incomingHeat, escape);
                    coolHeat = context.Evaluate(turn, false);
                    if (fireUtility > 0)
                    {
                        fireHeat = context.Evaluate(turn, true);
                        heatCost = Math.Min(fireHeat.Value.Cost * heatWeights.movementHorizon,
                            coolHeat.Value.Cost * heatWeights.movementHorizon + fireUtility);
                    }
                    else heatCost = coolHeat.Value.Cost * heatWeights.movementHorizon;
                }
                return new Score(fireUtility, exposure * weights.exposure * safetyBias,
                    range * attackBias, CombatGeometry.TargetModifier(projected) * weights.mobility * safetyBias,
                    cover * weights.cover * safetyBias, Math.Clamp(height, -3, 3) * weights.elevation,
                    risk * weights.hazards * safetyBias, cost * weights.cost, heatCost, fireHeat, coolHeat);
            }

            double RouteRisk(MovementPlan plan)
            {
                if (plan.IsFlight && plan.FlightDestination?.Altitude.HasValue == true) return 0;
                var route = plan.LockedPath;
                int first = plan.IsFlight || plan.Mode == MovementMode.Jump ? route.Count - 1 : 1;
                double total = 0;
                for (int i = first; i < route.Count; i++)
                {
                    bool deck = !plan.IsFlight && !plan.IsSwimming && plan.LockedBridge[i].Altitude is { } at && map.LiveBridgeAt(route[i], at) != null;
                    total += HexRisk(route[i], plan.Mode, deck);
                }
                if (unit.Bogged && plan.Mode != MovementMode.Jump && !plan.IsFlight) total += 1;
                return total;
            }

            double HexRisk(Hex hex, MovementMode mode, bool deck)
            {
                var tile = map[hex];
                var environment = map.Environment?.At(hex) ?? EnvironmentalHex.None;
                double value = (environment & (EnvironmentalHex.Fire | EnvironmentalHex.CorrosivePool)) != 0 ? 2 : 0;
                if (map.HasRule(OptionalBattleRules.Skidding) && (mode == MovementMode.Sprint &&
                    (deck || tile.TerrainId is "road" or "paved" or "ice" or "thin-ice") ||
                    !deck && mode == MovementMode.Jump && tile.TerrainId is ("ice" or "thin-ice"))) value += 0.75;
                if (deck || !map.HasRule(OptionalBattleRules.AdvancedTerrain)) return value;
                if (tile.RapidsFlow.HasValue) value += 1.5;
                return value + (tile.TerrainId switch
                {
                    "magma-liquid" or "quicksand" => 4, "magma-crust" or "thin-ice" => 2,
                    "swamp" or "mud" or "tundra" or "snow" => 1, _ => 0
                });
            }

            void Remember(string key, string label, Score score, double rank)
            {
                if (rejected == null) return;
                int existing = rejected.FindIndex(entry => entry.Destination == key);
                if (existing >= 0)
                {
                    if (rejected[existing].Rank >= rank) return;
                    rejected.RemoveAt(existing);
                }
                int index = rejected.FindIndex(entry => rank > entry.Rank);
                if (index < 0) index = rejected.Count;
                rejected.Insert(index, (key, label, score, rank));
                if (rejected.Count > 4) rejected.RemoveAt(4);
            }
        }

        private static int Vegetation(Tile tile) => tile.TerrainId is "woods" or "light-woods" or "heavy-woods" or "ultra-heavy-woods" ? 1 : 0;

        private static bool Lock(MovementPlan plan, Destination destination)
        {
            if (plan.IsFlight && !plan.SetFlightAltitude(destination.Level)) return false;
            if (plan.HasElevatedRouting && plan.BuildingEntry != true && !plan.ChooseDestinationElevation(destination.Hex, destination.Level)) return false;
            if (!plan.MatchesDestination(destination.Hex) && !plan.LockFinalWaypoint(destination.Hex)) return false;
            return plan.LockDestination() && plan.CanCommit(plan.Destination);
        }

        private static void Reset(MovementPlan plan)
        {
            while (plan.CanUndo)
                if (!plan.UndoFinalWaypoint()) break;
        }
    }
}
