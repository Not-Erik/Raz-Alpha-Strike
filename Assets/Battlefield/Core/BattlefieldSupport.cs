using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BattlefieldSupport
    {
        LightStrike, LightBombing, HeavyStrike, HeavyBombing, Strafing,
        LightAirCover, HeavyAirCover, Thumper, Sniper, LongTom, LightMines, MediumMines, HeavyMines
    }

    public enum SupportTarget { Unit, Point, Lane, Reaction, Minefield }

    public readonly struct SupportProfile
    {
        public string Name { get; }
        public SupportTarget Target { get; }
        public int Number { get; }
        public int Damage { get; }
        public int Fringe { get; }
        public int Radius { get; }
        internal int HalfPoints { get; }
        public decimal Cost => HalfPoints / 2m;
        internal SupportProfile(string name, SupportTarget target, int halfPoints, int number, int damage,
            int radius = 0, int fringe = 0)
        {
            Name = name; Target = target; HalfPoints = halfPoints; Number = number;
            Damage = damage; Radius = radius; Fringe = fringe;
        }
    }

    public static class SupportRules
    {
        private static readonly SupportProfile[] Profiles =
        {
            new("Light Strike", SupportTarget.Unit, 4, 5, 1),
            new("Light Bombing", SupportTarget.Point, 6, 5, 1, radius: 1),
            new("Heavy Strike", SupportTarget.Unit, 6, 6, 2),
            new("Heavy Bombing", SupportTarget.Point, 8, 7, 2, radius: 1),
            new("Strafing", SupportTarget.Lane, 10, 7, 2),
            new("Light Air Cover", SupportTarget.Reaction, 2, 0, 0),
            new("Heavy Air Cover", SupportTarget.Reaction, 4, 0, 0),
            new("Thumper", SupportTarget.Point, 4, 7, 1, radius: 1),
            new("Sniper", SupportTarget.Point, 6, 8, 2, radius: 1),
            new("Long Tom", SupportTarget.Point, 10, 9, 3, radius: 2, fringe: 1),
            new("Light Minefield", SupportTarget.Minefield, 1, 9, 1, radius: 2),
            new("Medium Minefield", SupportTarget.Minefield, 4, 8, 2, radius: 2),
            new("Heavy Minefield", SupportTarget.Minefield, 8, 7, 3, radius: 2)
        };

        public static int Count => Profiles.Length;
        public static SupportProfile Profile(BattlefieldSupport kind) =>
            (uint)kind < Profiles.Length ? Profiles[(int)kind] : default;

        public static int AirCoverNumber(BattlefieldSupport cover, BattlefieldSupport attack) => (cover, attack) switch
        {
            (BattlefieldSupport.LightAirCover, BattlefieldSupport.LightStrike) => 3,
            (BattlefieldSupport.LightAirCover, BattlefieldSupport.LightBombing) => 4,
            (BattlefieldSupport.LightAirCover, BattlefieldSupport.HeavyStrike) => 9,
            (BattlefieldSupport.LightAirCover, BattlefieldSupport.HeavyBombing or BattlefieldSupport.Strafing) => 11,
            (BattlefieldSupport.HeavyAirCover, BattlefieldSupport.LightStrike or BattlefieldSupport.LightBombing) => 9,
            (BattlefieldSupport.HeavyAirCover, BattlefieldSupport.HeavyStrike) => 5,
            (BattlefieldSupport.HeavyAirCover, BattlefieldSupport.HeavyBombing or BattlefieldSupport.Strafing) => 6,
            _ => 0
        };

        internal static bool AirAttack(BattlefieldSupport option) => option <= BattlefieldSupport.Strafing;

        public static bool TryLane(Hex start, Hex end, out HexDirection direction)
        {
            for (int i = 0; i < 6; i++)
            {
                direction = (HexDirection)i;
                if (Offset(start, direction, 4).Equals(end)) return true;
            }
            direction = default;
            return false;
        }

        public static Hex Offset(Hex start, HexDirection direction, int count)
        {
            var next = start.Neighbor(direction);
            return new Hex(start.Q + (next.Q - start.Q) * count, start.R + (next.R - start.R) * count);
        }
    }

    public readonly struct SupportPreview
    {
        public BattlefieldSupport Kind { get; }
        public SupportProfile Profile => SupportRules.Profile(Kind);
        public string Reason { get; }
        public bool Legal => Reason == null;
        public Hex Point { get; }
        public Hex? LaneEnd { get; }
        public UnitState Target { get; }
        public double HitChance => Legal ? CombatGeometry.SuccessfulRolls(Profile.Number) / 36.0 : 0;

        internal SupportPreview(BattlefieldSupport kind, string reason, Hex point, Hex? laneEnd, UnitState target)
        { Kind = kind; Reason = reason; Point = point; LaneEnd = laneEnd; Target = target; }
    }

    public readonly struct SupportMinefield
    {
        public Team Owner { get; }
        public BattlefieldSupport Kind { get; }
        public Hex Center { get; }
        public SupportProfile Profile => SupportRules.Profile(Kind);

        internal SupportMinefield(Team owner, BattlefieldSupport kind, Hex center)
        { Owner = owner; Kind = kind; Center = center; }

        public bool Covers(Hex point) => Center.Distance(point) <= Profile.Radius;
    }

    public sealed partial class BattleTurn
    {
        private readonly int[,] supportInventory = new int[2, SupportRules.Count];
        private readonly int[] supportUnallocated = new int[2];
        private readonly bool[] supportSetupDone = new bool[2];
        private readonly List<SupportMinefield> supportMinefields = new();
        private readonly List<(Team Side, SupportPreview Shot)> supportOrders = new();
        private (Team Side, SupportPreview Shot)? supportReaction;
        private bool supportPreallocated;

        public bool BattlefieldSupportEnabled { get; private set; }
        public Team? SupportSetupTeam => !BattlefieldSupportEnabled ? null : !supportSetupDone[0] ? Team.Allied :
            !supportSetupDone[1] ? Team.Enemy : null;
        public Team? SupportDefender => supportReaction is { } incoming ? Opponent(incoming.Side) : (Team?)null;
        public SupportPreview? IncomingSupport => supportReaction?.Shot;
        public IReadOnlyList<SupportMinefield> SupportMinefields { get; private set; }
        public event Action SupportMinefieldsChanged;

        private static Team Opponent(Team side) => side == Team.Allied ? Team.Enemy : Team.Allied;

        private void ConfigureBattlefieldSupport(bool enabled, int allied, int enemy)
        {
            if (allied < 0 || enemy < 0 || allied > int.MaxValue / 2 || enemy > int.MaxValue / 2)
                throw new ArgumentOutOfRangeException(nameof(allied), "Support budgets must be nonnegative whole BSP.");
            BattlefieldSupportEnabled = enabled;
            SupportMinefields = supportMinefields.AsReadOnly();
            supportUnallocated[0] = enabled ? allied * 2 : 0;
            supportUnallocated[1] = enabled ? enemy * 2 : 0;
            supportSetupDone[0] = supportUnallocated[0] == 0;
            supportSetupDone[1] = supportUnallocated[1] == 0;
        }

        // Accept both rosters before support setup so one invalid plan cannot partially spend BSP.
        public bool TryPreallocateSupport(IReadOnlyList<int> allied, IReadOnlyList<int> enemy)
        {
            if (supportPreallocated || Number != 1 || Phase != TurnPhase.Initiative ||
                !Fits(Team.Allied, allied) || !Fits(Team.Enemy, enemy)) return false;
            Reserve(Team.Allied, allied);
            Reserve(Team.Enemy, enemy);
            supportPreallocated = true;
            return true;

            bool Fits(Team side, IReadOnlyList<int> plan)
            {
                if (plan == null || plan.Count != SupportRules.Count) return false;
                long price = 0;
                for (int i = 0; i < plan.Count; i++)
                {
                    var profile = SupportRules.Profile((BattlefieldSupport)i);
                    if (plan[i] < 0 || plan[i] > 0 && (supportSetupDone[(int)side] ||
                        supportInventory[(int)side, i] != 0 || Mission?.Definition.AllowsSupport(side, (BattlefieldSupport)i) == false ||
                        profile.Target == SupportTarget.Minefield &&
                        !roster.Map.HasRule(OptionalBattleRules.Minefields))) return false;
                    price += (long)plan[i] * profile.HalfPoints;
                }
                return price <= supportUnallocated[(int)side];
            }

            void Reserve(Team side, IReadOnlyList<int> plan)
            {
                for (int i = 0; i < plan.Count; i++)
                {
                    supportInventory[(int)side, i] += plan[i];
                    supportUnallocated[(int)side] -= plan[i] * SupportRules.Profile((BattlefieldSupport)i).HalfPoints;
                }
            }
        }

        internal void GrantCampaignStrike(BattlefieldSupport kind, int count)
        {
            if (!BattlefieldSupportEnabled || kind is not (BattlefieldSupport.LightStrike or BattlefieldSupport.HeavyStrike) ||
                Mission?.Definition.AllowsSupport(Team.Allied, kind) == false || count is < 1 or > 3)
                throw new InvalidOperationException("This contract strike cannot be deployed here.");
            supportInventory[(int)Team.Allied, (int)kind] += count;
        }

        public decimal RemainingSupportPoints(Team side) => (uint)side < 2 ? supportUnallocated[(int)side] / 2m : 0;

        public int SupportCount(Team side, BattlefieldSupport kind) =>
            (uint)side < 2 && (uint)kind < SupportRules.Count ? supportInventory[(int)side, (int)kind] : 0;

        public bool CanPurchaseSupport(Team side, BattlefieldSupport kind)
        {
            var profile = SupportRules.Profile(kind);
            return SupportSetupTeam == side && profile.Name != null && profile.HalfPoints <= supportUnallocated[(int)side] &&
                Mission?.Definition.AllowsSupport(side, kind) != false &&
                (profile.Target != SupportTarget.Minefield || roster.Map.HasRule(OptionalBattleRules.Minefields));
        }

        public bool PurchaseSupport(Team side, BattlefieldSupport kind)
        {
            if (!CanPurchaseSupport(side, kind)) return false;
            var profile = SupportRules.Profile(kind);
            supportUnallocated[(int)side] -= profile.HalfPoints;
            supportInventory[(int)side, (int)kind]++;
            return true;
        }

        public bool RefundSupport(Team side, BattlefieldSupport kind)
        {
            if (SupportSetupTeam != side || SupportCount(side, kind) == 0) return false;
            SpendSupport(side, kind);
            supportUnallocated[(int)side] += SupportRules.Profile(kind).HalfPoints;
            return true;
        }

        public bool CanPlaceSupportMinefield(Team side, BattlefieldSupport kind, Hex point)
        {
            var profile = SupportRules.Profile(kind);
            return roster.Map.HasRule(OptionalBattleRules.Minefields) && SupportSetupTeam == side && profile.Target == SupportTarget.Minefield && SupportCount(side, kind) > 0 &&
                roster.Map.Contains(point) && !supportMinefields.Exists(field =>
                    field.Center.Distance(point) <= field.Profile.Radius + profile.Radius);
        }

        public bool PlaceSupportMinefield(Team side, BattlefieldSupport kind, Hex point)
        {
            if (!CanPlaceSupportMinefield(side, kind, point)) return false;
            supportMinefields.Add(new SupportMinefield(side, kind, point));
            SpendSupport(side, kind);
            SupportMinefieldsChanged?.Invoke();
            return true;
        }

        public bool CompleteSupportSetup(Team side)
        {
            if (SupportSetupTeam != side) return false;
            for (var mine = BattlefieldSupport.LightMines; mine <= BattlefieldSupport.HeavyMines; mine++)
                if (SupportCount(side, mine) > 0) return false;
            supportSetupDone[(int)side] = true;
            Log($"{side} BSP setup locked.");
            SupportMinefieldsChanged?.Invoke();
            if (SupportSetupTeam == null)
            {
                foreach (var field in supportMinefields)
                    Log($"{field.Owner} BSP {field.Profile.Name} deployed at {field.Center.ToOffset()}.");
            }
            return true;
        }

        private void SpendSupport(Team side, BattlefieldSupport kind) => supportInventory[(int)side, (int)kind]--;

        public SupportPreview PreviewSupport(Team side, BattlefieldSupport kind, Hex point, UnitState target = null, Hex? laneEnd = null)
        {
            var profile = SupportRules.Profile(kind);
            string reason = null;
            if (combatWork != null || !BattlefieldSupportEnabled || Conclusion != BattleConclusion.Ongoing || Phase != TurnPhase.Combat ||
                ActiveTeam != side || SupportDefender.HasValue || SupportCount(side, kind) == 0)
                reason = "Support is unavailable in this combat slot.";
            else if (profile.Target == SupportTarget.Unit)
            {
                if (target?.IsInteriorInfantry == true)
                    reason = "Use area support against infantry inside a building.";
                else if (target == null || target.Team == side || !SupportTargetEligible(target))
                    reason = "Choose an opposing unit above the water surface.";
                else point = target.Position;
            }
            else if (profile.Target == SupportTarget.Lane)
            {
                if (!roster.Map.Contains(point) || !laneEnd.HasValue || !roster.Map.Contains(laneEnd.Value) ||
                    !SupportRules.TryLane(point, laneEnd.Value, out _))
                    reason = "Choose five consecutive hexes in a straight line.";
            }
            else if (profile.Target != SupportTarget.Point || !roster.Map.Contains(point))
                reason = "Choose a battlefield point of impact.";
            if (profile.Target != SupportTarget.Unit) target = null;
            return new SupportPreview(kind, reason, point, laneEnd, target);
        }

        private bool SupportTargetEligible(UnitState target) => target?.Definition.Profile is { } profile &&
            roster.Owns(target) && !target.IsDestroyed && target.Carrier == null &&
            (target.WaterDepthOn(roster.Map[target.Position]) < profile.Height);

        private bool HasBspAttack(Team side)
        {
            for (var kind = BattlefieldSupport.LightStrike; kind <= BattlefieldSupport.LongTom; kind++)
            {
                if (SupportCount(side, kind) == 0) continue;
                var target = SupportRules.Profile(kind).Target;
                if (target is SupportTarget.Point or SupportTarget.Lane) return true;
                if (target == SupportTarget.Unit)
                    foreach (var unit in roster.Units)
                        if (unit.Team != side && !unit.IsInteriorInfantry && SupportTargetEligible(unit)) return true;
            }
            return false;
        }

        public bool DeclareSupport(Team side, BattlefieldSupport kind, Hex point, UnitState target = null, Hex? laneEnd = null)
        {
            var preview = PreviewSupport(side, kind, point, target, laneEnd);
            if (!preview.Legal) return false;
            SpendSupport(side, kind);
            Log($"{side} BSP declares {preview.Profile.Name} at {preview.Point.ToOffset()}" +
                (preview.LaneEnd is { } end ? $" to {end.ToOffset()}" : preview.Target != null ? $" against {BattleDamage.Name(preview.Target)}" : "") +
                $" (fixed TN {preview.Profile.Number}).");
            if (SupportRules.AirAttack(kind) && HasAirCover(Opponent(side), kind)) supportReaction = (side, preview);
            else supportOrders.Add((side, preview));
            return true;
        }

        private bool HasAirCover(Team side, BattlefieldSupport attack) =>
            AvailableAirCover(side, BattlefieldSupport.LightAirCover, attack) ||
            AvailableAirCover(side, BattlefieldSupport.HeavyAirCover, attack);

        private bool AvailableAirCover(Team side, BattlefieldSupport cover, BattlefieldSupport attack) =>
            SupportCount(side, cover) > 0 && SupportRules.AirCoverNumber(cover, attack) > 0;

        public bool CanRespondWith(Team side, BattlefieldSupport cover) => supportReaction is { } incoming &&
            Opponent(incoming.Side) == side && AvailableAirCover(side, cover, incoming.Shot.Kind);

        public bool RespondToSupport(Team side, BattlefieldSupport? cover)
        {
            if (supportReaction is not { } incoming || Opponent(incoming.Side) != side) return false;
            if (cover.HasValue && !CanRespondWith(side, cover.Value)) return false;
            supportReaction = null;
            if (cover.HasValue)
            {
                SpendSupport(side, cover.Value);
                int number = SupportRules.AirCoverNumber(cover.Value, incoming.Shot.Kind);
                int first = CombatD6(), second = CombatD6();
                bool intercepted = first + second >= number;
                Log($"{side} BSP {SupportRules.Profile(cover.Value).Name}: {first}+{second} vs TN {number} " +
                    (intercepted ? "intercepted. Offensive support spent without a roll." : "failed to intercept."),
                    detail: $"{incoming.Shot.Profile.Name}: fixed Air Cover matchup TN {number}; {first}+{second} = {first + second}. " +
                        (intercepted ? $"Prevents the attack's base {incoming.Shot.Profile.Damage} damage profile." : "Incoming attack proceeds."));
                if (intercepted) return true;
            }
            else Log($"{side} declined BSP Air Cover.");
            supportOrders.Add(incoming);
            return true;
        }

        private void ResolveBsp(Team side)
        {
            foreach (var order in supportOrders)
            {
                if (order.Side != side) continue;
                var shot = order.Shot;
                var profile = shot.Profile;
                if (profile.Target == SupportTarget.Unit)
                {
                    if (!shot.Target.IsInteriorInfantry && SupportTargetEligible(shot.Target)) ResolveSupportTarget(shot, shot.Target);
                    else Log($"{profile.Name}: target no longer eligible. Support spent.");
                    continue;
                }
                if (profile.Target == SupportTarget.Lane)
                {
                    SupportRules.TryLane(shot.Point, shot.LaneEnd.Value, out var direction);
                    for (int i = 0; i < 5; i++)
                    {
                        var point = SupportRules.Offset(shot.Point, direction, i);
                        foreach (var unit in roster.Units)
                            if (unit.Position.Equals(point) && SupportTargetEligible(unit) && !unit.Airborne)
                                ResolveSupportTarget(shot, unit);
                    }
                    continue;
                }
                var impact = shot.Point;
                int first = CombatD6(), second = CombatD6();
                bool hit = first + second >= profile.Number;
                string scatter = "";
                if (!hit)
                {
                    int direction = CombatD6(), distance = CombatD6();
                    impact = SupportRules.Offset(impact, (HexDirection)(direction - 1), distance);
                    scatter = $", scatter dice {direction} (direction), {distance} ({distance * 2} inches)";
                }
                Log($"{side} BSP {profile.Name}: {first}+{second} vs TN {profile.Number}{scatter}. Impact {impact.ToOffset()}.",
                    detail: $"Fixed support TN {profile.Number}; rolled {first + second} → {(hit ? "hit" : "scatter")}. " +
                        $"Aim {shot.Point.ToOffset()}, impact {impact.ToOffset()}, damage profile {profile.Damage}/{profile.Fringe} (inner/outer).");
                if (roster.Map.Contains(impact)) ArtilleryImpact?.Invoke(impact, profile.Radius);
                EnvironmentalBlast(impact, profile.Radius, profile.Damage, profile.Fringe);
                foreach (var target in roster.Units)
                {
                    int distance = impact.Distance(target.Position);
                    if (distance > profile.Radius) continue;
                    if (!SupportTargetEligible(target))
                    {
                        Log(null, detail: $"{BattleDamage.Name(target)} is within the BSP footprint and ineligible for its damage.");
                        continue;
                    }
                    int points = distance <= 1 ? profile.Damage : profile.Fringe;
                    Log(null, detail: $"BSP blast against {BattleDamage.Name(target)}: {distance} hexes from impact → {points} base damage.");
                    DealSupportDamage(shot.Kind, target, points, hit && first == 6 && second == 6, area: true);
                }
                DamageBuildingsInBlast(impact, profile.Radius, distance => distance <= 1 ? profile.Damage : profile.Fringe,
                    $"BSP {profile.Name}");
            }
            supportOrders.RemoveAll(order => order.Side == side);
        }

        private void ResolveSupportTarget(SupportPreview shot, UnitState target)
        {
            int first = CombatD6(), second = CombatD6();
            bool hit = first + second >= shot.Profile.Number;
            Log($"BSP {shot.Profile.Name} against {BattleDamage.Name(target)}: {first}+{second} vs TN {shot.Profile.Number}, " +
                (hit ? "hit." : "miss."),
                detail: $"Fixed support TN {shot.Profile.Number}; {first}+{second} = {first + second}. " +
                    $"Base {shot.Profile.Damage} damage on hit → {(hit ? shot.Profile.Damage : 0)} before defenses.");
            if (hit) DealSupportDamage(shot.Kind, target, shot.Profile.Damage, first == 6 && second == 6, area: false);
        }

        private void DealSupportDamage(BattlefieldSupport kind, UnitState target, int points, bool natural, bool area)
        {
            if (points <= 0) return;
            bool reflectiveStrafe = kind == BattlefieldSupport.Strafing && target.HasArmorAbility("RFA");
            int applied = reflectiveStrafe ? Math.Max(1, points / 2) : points;
            Log($"BSP {SupportRules.Profile(kind).Name} damage to {BattleDamage.Name(target)}: {points}" +
                (reflectiveStrafe ? $" − RFA = {applied}." : ". Fixed support profile, no unit attack modifiers."));
            damage.RecordBsp(target, applied, natural, area, CombatD6);
        }

        internal void ResolveSupportMines(MovementPlan plan)
        {
            if (supportMinefields.Count == 0 || plan.CommittedMode == MovementMode.Standstill) return;
            if (plan.Mode == MovementMode.Jump || plan.IsFlight)
            {
                if ((!plan.IsFlight || plan.FlightDestination?.Altitude == null) && !plan.DestinationBridgeLevel.HasValue)
                    CheckSupportMine(plan.Unit, plan.Destination, entryFrom: null);
                return;
            }
            for (int i = 1; i < plan.LockedPath.Count; i++)
                if (!plan.HasBridgeRouting || !plan.LockedBridge[i].Altitude.HasValue)
                    CheckSupportMine(plan.Unit, plan.LockedPath[i], plan.HasBridgeRouting && plan.LockedBridge[i - 1].Altitude.HasValue
                        ? null : plan.LockedPath[i - 1]);
        }

        private void CheckSupportMine(UnitState unit, Hex point, Hex? entryFrom)
        {
            if (unit.Lethal) return;
            int index = supportMinefields.FindIndex(field =>
                field.Covers(point) && (!entryFrom.HasValue || !field.Covers(entryFrom.Value)));
            if (index < 0) return;
            var mine = supportMinefields[index];
            int a = CombatD6(), b = CombatD6();
            bool hit = a + b >= mine.Profile.Number;
            Log($"BSP {mine.Profile.Name} at {point.ToOffset()} against {BattleDamage.Name(unit)}: " +
                $"{a}+{b} vs TN {mine.Profile.Number}, {(hit ? $"hit for {mine.Profile.Damage}, field cleared" : "miss, field remains")}.");
            if (!hit) return;
            supportMinefields.RemoveAt(index);
            ArtilleryImpact?.Invoke(point, 0);
            EnvironmentalBlast(point, 0, mine.Profile.Damage);
            SupportMinefieldsChanged?.Invoke();
            damage.RecordMine(unit, mine.Profile.Damage);
        }
    }
}
