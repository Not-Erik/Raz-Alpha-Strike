using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum WeaponRange { Short, Medium, Long, Outside }

    public readonly struct AttackPreview
    {
        public bool Legal => Reason == null;
        private readonly string reason;
        private readonly AttackMethod method;
        public string Reason => reason ?? (Number > 12 && (Number > 14 || !FlakAvailable) ? "Target number exceeds 12." : null);
        public int Distance { get; }
        public WeaponRange Range { get; }
        public int Skill { get; }
        public int Attacker { get; }
        public int Target { get; }
        public int DistanceModifier { get; }
        public int Woods { get; }
        public int Cover { get; }
        public int Water { get; }
        public int Secondary { get; }
        public DamagePotential Damage { get; }
        public DamagePotential FlakRating { get; }
        public WeaponRollAllocation Allocation { get; }
        private readonly int heatRollLimit;
        public bool HasCompetingDesignation => heatRollLimit > 0 && FlakRating.Points > 0 &&
            (long)FlakRating.Points + heatRollLimit > RollCount(AttackMethod.MultipleAttackRolls);
        public bool FlakAvailable => method == AttackMethod.Standard ? FlakRating.Points > 0 || FlakRating.Minimal : Allocation.Flak > 0;
        public bool AirborneTarget { get; }
        public int Stealth { get; }
        public bool SubmergedTarget { get; }
        public bool PartiallySubmerged { get; }
        public Hex? CoverBuilding { get; }
        public int RearBonus { get; }
        public bool HalveDamage { get; }
        public int Number => Secondary + Skill + Attacker + Target + DistanceModifier + Woods + Cover + Water;
        public int Hits => Legal ? CombatGeometry.SuccessfulRolls(Number) : 0;

        internal AttackPreview(string reason, int distance, WeaponRange range, int skill, int attacker, int target,
            int rangeModifier, int woods, int cover, int water, DamagePotential damage = default,
            bool submergedTarget = false, int rearBonus = 0, bool halveDamage = false, int secondary = 0, bool partiallySubmerged = false, Hex? coverBuilding = null, int minimalBonus = 0, bool airborneTarget = false, DamagePotential flak = default, int heatRollLimit = 0,
            AttackMethod method = AttackMethod.Standard, WeaponRollAllocation allocation = default, int stealth = 0)
        {
            this.minimalBonus = minimalBonus;
            this.reason = reason;
            this.method = method;
            FlakRating = flak;
            this.heatRollLimit = heatRollLimit;
            Allocation = allocation;
            Stealth = stealth;
            Distance = distance;
            Range = range;
            Skill = skill;
            Attacker = attacker;
            Target = target;
            DistanceModifier = rangeModifier;
            Woods = woods;
            Cover = cover;
            Water = water;
            Damage = damage;
            AirborneTarget = airborneTarget;
            SubmergedTarget = submergedTarget;
            PartiallySubmerged = partiallySubmerged;
            CoverBuilding = coverBuilding;
            RearBonus = rearBonus;
            HalveDamage = halveDamage;
            Secondary = secondary;
        }

        internal AttackPreview Allocate(int points, int secondary) =>
            new AttackPreview(reason,
                Distance, Range, Skill, Attacker, Target, DistanceModifier, Woods, Cover, Water,
                new DamagePotential(points), SubmergedTarget, RearBonus, HalveDamage, secondary, PartiallySubmerged, CoverBuilding,
                airborneTarget: AirborneTarget, flak: FlakRating, heatRollLimit: heatRollLimit, method: method, stealth: Stealth);

        internal AttackPreview WithOverheat(int points) =>
            new AttackPreview(reason, Distance, Range, Skill, Attacker, Target, DistanceModifier, Woods, Cover, Water,
                Damage.Minimal ? Damage : new DamagePotential(Damage.Points + points), SubmergedTarget,
                RearBonus, HalveDamage, Secondary, PartiallySubmerged, CoverBuilding, Damage.Minimal ? points : 0, AirborneTarget,
                FlakRating, heatRollLimit, method, stealth: Stealth);

        internal int FlakRollLimit(int availableRating) => Math.Min(availableRating, RollCount(AttackMethod.MultipleAttackRolls));

        internal AttackPreview WithAllocation(AttackMethod attackMethod, int? flakRolls = null, int? availableRating = null)
        {
            var allocation = default(WeaponRollAllocation);
            if (attackMethod == AttackMethod.Standard)
            {
                if (flakRolls is not (null or 0)) return Unavailable("FLK roll designation requires a point-roll method.");
            }
            else
            {
                int limit = Math.Min(FlakRating.Points, availableRating ?? FlakRating.Points);
                int assigned = flakRolls ?? (HasCompetingDesignation ? 0 : FlakRollLimit(limit));
                if (!WeaponRollAllocation.TryCreate(RollCount(attackMethod), limit, assigned, 0, 0, out allocation))
                    return Unavailable("FLK designation exceeds the available rating or rolls.");
            }
            return new AttackPreview(reason, Distance, Range, Skill, Attacker, Target, DistanceModifier, Woods, Cover, Water,
                Damage, SubmergedTarget, RearBonus, HalveDamage, Secondary, PartiallySubmerged, CoverBuilding,
                minimalBonus, AirborneTarget, FlakRating, heatRollLimit, attackMethod, allocation, Stealth);
        }

        private readonly int minimalBonus;
        internal int BonusDamage => RearBonus + minimalBonus;
        public int MaximumDamage => ModifyDamage((Damage.Minimal ? 1 : Damage.Points) + BonusDamage);
        public int MinimumDamageOnHit => Damage.Minimal ? ModifyDamage(BonusDamage) : MaximumDamage;
        internal int RollCount(AttackMethod method) => method == AttackMethod.Standard ? 1 : Math.Max(1, MaximumDamage);
        internal int ModifyDamage(int points) => HalveDamage && points > 0 ? Math.Max(1, points / 2) : points;

        public double HitChance(AttackMethod method) => Legal
            ? AttackResolution.HitChance(Number, RollCount(method), method)
            : 0;

        public double PointHitChance => Hits / 36.0;

        public double DamageChance(AttackMethod method) => Outcome(method).DamageChance;
        public int MinimumDamage(AttackMethod method) => Outcome(method).MinimumDamage;

        public double FlakPointChance => Legal && Allocation.Flak > 0
            ? CombatGeometry.SuccessfulRolls(Number - 2) / 36.0 : 0;

        public AttackOdds Outcome(AttackMethod method)
        {
            if (!Legal) return default;
            double hit = PointHitChance;
            double flak = CombatGeometry.SuccessfulRolls(Number - 2) / 36.0;
            if (method == AttackMethod.Standard)
            {
                double near = FlakAvailable ? flak - hit : 0;
                int maxOnFlak = ModifyDamage(FlakRating.Minimal ? 1 : FlakRating.Points);
                int minOnFlak = FlakRating.Minimal ? 0 : maxOnFlak;
                double chance = hit * PositiveChance(MinimumDamageOnHit, MaximumDamage) +
                    near * PositiveChance(minOnFlak, maxOnFlak);
                double expected = hit * (MinimumDamageOnHit + MaximumDamage) / 2 +
                    near * (minOnFlak + maxOnFlak) / 2;
                int min = 1 - hit - near > 1e-10 ? 0 :
                    hit == 0 ? minOnFlak : near == 0 ? MinimumDamageOnHit : Math.Min(MinimumDamageOnHit, minOnFlak);
                int max = Math.Max(hit > 0 ? MaximumDamage : 0, near > 0 ? maxOnFlak : 0);
                return new AttackOdds(chance, expected, min, max);
            }

            int flakRolls = Allocation.Flak;
            int normalRolls = RollCount(method) - flakRolls;
            int minimal = Damage.Minimal && normalRolls > 0 ? 1 : 0;
            normalRolls -= minimal;
            double noDamage = NoPointDamage(hit, flak, normalRolls, flakRolls, minimal);
            if (method == AttackMethod.DualFactor)
            {
                noDamage = 0;
                for (int pilot = 1; pilot <= 6; pilot++)
                    noDamage += NoPointDamage(Math.Clamp(7.0 + pilot - Number, 0, 6) / 6,
                        Math.Clamp(9.0 + pilot - Number, 0, 6) / 6, normalRolls, flakRolls, minimal) / 6;
            }
            return new AttackOdds(1 - noDamage, hit * (normalRolls + 0.5 * minimal) + flak * flakRolls,
                (hit == 1 ? normalRolls : 0) + (flak == 1 ? flakRolls : 0),
                (hit > 0 ? normalRolls + minimal : 0) + (flak > 0 ? flakRolls : 0));
        }

        private static double PositiveChance(int min, int max) => min > 0 ? 1 : max > 0 ? 0.5 : 0;
        private static double NoPointDamage(double hit, double flak, int normalRolls, int flakRolls, int minimal) =>
            Math.Pow(1 - hit, normalRolls) * Math.Pow(1 - flak, flakRolls) * (1 - hit * minimal / 2);

        internal static AttackPreview Unavailable(string reason) =>
            new AttackPreview(reason, 0, WeaponRange.Outside, 0, 0, 0, 0, 0, 0, 0);
    }

    public readonly struct Sight
    {
        public string BlockedBy { get; }
        public bool Woods { get; }
        public bool Cover { get; }
        public bool Underwater { get; }
        public Hex? CoverBuilding { get; }

        internal Sight(string blocked, bool woods = false, bool cover = false, bool underwater = false, Hex? coverBuilding = null)
        {
            BlockedBy = blocked;
            Woods = woods;
            Cover = cover;
            Underwater = underwater;
            CoverBuilding = coverBuilding;
        }

    }

    public static class CombatGeometry
    {
        private const double EdgeTolerance = 1e-8;
        private static readonly double Apothem = Math.Sqrt(3) / 2;

        public static WeaponRange RangeOf(int hexes, bool underwater = false)
        {
            int inches = hexes * 2 * (underwater ? 2 : 1);
            if (inches <= 6) return WeaponRange.Short;
            if (inches <= 24) return WeaponRange.Medium;
            return inches <= 42 ? WeaponRange.Long : WeaponRange.Outside;
        }

        public static int SuccessfulRolls(int number)
        {
            int hits = 0;
            for (int roll = Math.Max(2, number); roll <= 12; roll++)
                hits += 6 - Math.Abs(7 - roll);
            return hits;
        }

        public static bool InArc(Hex origin, HexDirection facing, Hex target)
        {
            var (x, z) = origin.ToPlane();
            var (tx, tz) = target.ToPlane();
            double angle = (int)facing * Math.PI / 3;
            // The diagram's boundary is the rear base edge. At least half a
            // symmetric target base is in arc when its center is on that line.
            return (tx - x) * Math.Sin(angle) + (tz - z) * Math.Cos(angle) >= -Apothem - EdgeTolerance;
        }

        public static AttackPreview Preview(BattlefieldMap map, UnitState attacker, UnitState target)
        {
            if (target == null || attacker == null || target.Team == attacker.Team || target.Carrier != null || target.IsDestroyed || target.Definition.Profile == null)
                return AttackPreview.Unavailable("Select an opposing unit.");
            return Evaluate(map, attacker, target.Position, target, false);
        }

        public static AttackPreview PreviewBuilding(BattlefieldMap map, UnitState attacker, Hex target)
        {
            if (!map.Contains(target) || map[target].BuildingHeight == 0)
                return AttackPreview.Unavailable("Select a building.");
            return Evaluate(map, attacker, target, null, true);
        }

        private static AttackPreview Evaluate(BattlefieldMap map, UnitState attacker, Hex target, UnitState unit, bool building)
        {
            var profile = attacker?.Definition.Profile;
            if (profile == null || !map.Contains(attacker.Position) || !map.Contains(target))
                return AttackPreview.Unavailable("An on-map unit profile is required.");
            if (!attacker.CanAttack)
                return AttackPreview.Unavailable("Attacker cannot fire (shutdown, stunned crew or destruction).");
            if (attacker.Movement == MovementMode.Sprint)
                return AttackPreview.Unavailable("A sprinting unit cannot attack.");

            int distance = attacker.Position.Distance(target);
            var targetProfile = unit?.Definition.Profile;
            var sight = Trace(map, attacker.Position, target, building, profile, targetProfile, attacker.Altitude, unit?.Altitude);
            int depth = building || unit.Airborne ? 0 : GroundMovement.WaterDepth(map[target], targetProfile);
            bool submerged = depth > 0 && depth >= targetProfile.Height;
            bool halve = sight.Underwater && depth > 0 && !profile.HasAbility("ENE");
            int rear = building ? 0 : RearBonus(unit, attacker.Position);
            var range = RangeOf(distance, sight.Underwater);
            var potential = attacker.WeaponDamage(range);
            var flak = unit?.QualifiesForFlak == true ? attacker.AbilityDamage("FLK", range) : default;
            var heat = attacker.AbilityDamage("HT", range);
            int attackModifier = AttackerMovementModifier(attacker);
            attackModifier += attacker.WeaponAttackPenalty + profile.FireControlPenalty;
            int stealth = StealthModifier(targetProfile, range);
            int targetModifier = building ? -4 : TargetModifier(unit) + stealth;
            int rangeModifier = range == WeaponRange.Medium ? 2 : range == WeaponRange.Long ? 4 : 0;
            int woods = sight.Woods ? 1 : 0, cover = sight.Cover ? 1 : 0, water = sight.Underwater ? 1 : 0;
            string reason = sight.BlockedBy;
            if (reason == null)
            {
                if (profile.HasFacing && !InArc(attacker.Position, attacker.Facing, target)) reason = "Outside firing arc.";
                else if (range == WeaponRange.Outside) reason = "Beyond weapon range.";
                else if (potential.Points == 0 && !potential.Minimal)
                    reason = "No weapon damage at this range.";
            }
            return new AttackPreview(reason, distance, range, profile.Skill, attackModifier, targetModifier,
                rangeModifier, woods, cover, water, potential, submerged, rear, halve,
                partiallySubmerged: depth > 0 && !submerged, coverBuilding: sight.CoverBuilding, airborneTarget: unit?.Airborne == true, flak: flak, heatRollLimit: heat.Minimal ? 1 : heat.Points, stealth: stealth);
        }

        internal static bool HasAbility(UnitProfile profile, string code) => profile?.HasAbility(code) == true;

        internal static int RearBonus(UnitState target, Hex origin)
        {
            if (target.Definition.Profile?.HasFacing == false) return 0;
            var (x, z) = target.Position.ToPlane();
            var (fromX, fromZ) = origin.ToPlane();
            double angle = (int)target.Facing * Math.PI / 3;
            double rear = -(fromX - x) * Math.Sin(angle) - (fromZ - z) * Math.Cos(angle);
            double side = (fromX - x) * Math.Cos(angle) - (fromZ - z) * Math.Sin(angle);
            // At a vertex the defender can choose the non-rear side.
            return rear > Math.Sqrt(3) * Math.Abs(side) + EdgeTolerance ? 1 : 0;
        }

        internal static int AttackerMovementModifier(UnitState unit) => unit.Definition.Profile?.IsInfantry == true ? 0 :
            unit.Movement == MovementMode.Jump ? 2 : unit.Movement == MovementMode.Standstill || !unit.CanMove ? -1 : 0;

        internal static int TargetModifier(UnitState unit) => MovementTargetModifier(unit) + (unit.Airborne ? 1 : 0) +
            (unit.Definition.Profile?.Kind == UnitKind.BattleArmor ? 1 : 0) + (unit.DroppedThisTurn ? 3 : 0);

        private static int StealthModifier(UnitProfile profile, WeaponRange range) =>
            profile?.Kind != UnitKind.BattleArmor || !profile.HasAbility("STL") ? 0 : range switch
            {
                WeaponRange.Short or WeaponRange.Medium => 1,
                WeaponRange.Long => 2,
                _ => 0
            };

        private static int MovementTargetModifier(UnitState unit) => !unit.CanMove ? -4 :
            unit.Movement == MovementMode.Standstill || unit.Movement == MovementMode.Minimum ? 0 :
            unit.Movement == MovementMode.Jump ?
                unit.JumpTmm + 1 + unit.Definition.Profile.JumpTmmAdjustment : unit.GroundTmm;

        internal static bool CanJump(BattlefieldMap map, Hex from, Hex to, int jumpMove, UnitProfile profile = null)
        {
            Tile landing = map[to];
            long ceiling = (long)map[from].Elevation + jumpMove / 2;
            if (landing.BuildingHeight > 0 || landing.Elevation > ceiling || !GroundMovement.CanOccupy(landing, profile) ||
                landing.TerrainId is not ("clear" or "rough" or "woods" or "water")) return false;
            var (x, z) = from.ToPlane();
            var (tx, tz) = to.ToPlane();
            foreach (var cell in Candidates(map, from, to))
                if (Top(map[cell]) > ceiling && Clip(cell, x, z, tx - x, tz - z, out _, out _, out _)) return false;
            return true;
        }

        private static long Top(Tile tile) => (long)tile.Elevation + Math.Max(tile.BuildingHeight, tile.TerrainId == "woods" ? 2 : 0);

        public static Sight Trace(BattlefieldMap map, Hex from, Hex to, bool targetBuilding = false,
            UnitProfile attackerProfile = null, UnitProfile targetProfile = null,
            int? attackerAltitude = null, int? targetAltitude = null)
        {
            if (!map.Contains(from) || !map.Contains(to)) return new Sight("Outside battlefield.");
            Tile a = map[from], b = map[to];
            int targetLevel = targetAltitude ?? GroundMovement.Level(b, targetProfile);
            long aEye = (long)(attackerAltitude ?? GroundMovement.Level(a, attackerProfile)) + (attackerProfile?.Height ?? 2);
            long bEye = (long)targetLevel + (targetBuilding ? b.BuildingHeight : targetProfile?.Height ?? 2);
            bool submerged = a.TerrainId == "water" && aEye <= a.WaterSurface;
            bool targetUnder = !targetBuilding && b.TerrainId == "water" && bEye <= b.WaterSurface;
            bool targetWet = !targetBuilding && !targetAltitude.HasValue && GroundMovement.WaterDepth(b, targetProfile) > 0;
            bool canTakeCover = !targetBuilding && !targetAltitude.HasValue && (targetProfile?.IsMech ?? true);
            if ((targetUnder && !submerged) || (submerged && (!targetWet || a.WaterSurface != b.WaterSurface)))
                return new Sight("Water surface blocks line of sight.");
            if (from.Distance(to) == 1 && a.BuildingHeight > 0 && b.BuildingHeight > 0 &&
                a.Elevation != b.Elevation && !targetBuilding)
                return new Sight("Adjacent buildings at different levels require an interior LOS ruling.");

            var (x, z) = from.ToPlane();
            var (tx, tz) = to.ToPlane();
            double dx = tx - x, dz = tz - z;
            var crossed = new List<Hex>();
            var edges = new Dictionary<long, List<Hex>>();
            foreach (var cell in Candidates(map, from, to))
            {
                if (!Clip(cell, x, z, dx, dz, out bool edge, out bool point, out double middle)) continue;
                if (!edge || point) crossed.Add(cell);
                else
                {
                    long key = (long)Math.Round(middle * 100000000);
                    if (!edges.TryGetValue(key, out var options)) edges.Add(key, options = new List<Hex>(2));
                    options.Add(cell);
                }
            }

            var initial = new Interference { WoodsModifier = !targetAltitude.HasValue && b.TerrainId == "woods",
                Cover = canTakeCover && targetWet && !targetUnder };
            foreach (var cell in crossed)
            {
                var blocked = ReadCell(map, cell, from, to, aEye, bEye, submerged, canTakeCover, ref initial);
                if (blocked != null) return new Sight(blocked);
            }

            // The defender chooses at each shared border. Retain only distinct
            // nonblocking modifier states, so alternating favorable sides is legal.
            if (edges.Count == 0) return new Sight(null, initial.WoodsModifier, initial.Cover, submerged, initial.CoverBuilding);
            var candidates = new List<Interference> { initial };
            var next = new List<Interference>();
            foreach (var options in edges.Values)
            {
                next.Clear();
                foreach (var state in candidates)
                foreach (var cell in options)
                {
                    var candidate = state;
                    var blocked = ReadCell(map, cell, from, to, aEye, bEye, submerged, canTakeCover, ref candidate);
                    if (blocked != null) return new Sight(blocked);
                    if (!next.Exists(item => item.Key == candidate.Key)) next.Add(candidate);
                }
                (candidates, next) = (next, candidates);
            }
            var best = candidates[0];
            foreach (var state in candidates)
                if (state.Score > best.Score) best = state;
            return new Sight(null, best.WoodsModifier, best.Cover, submerged, best.CoverBuilding);
        }

        private struct Interference
        {
            public int WoodsCount;
            public bool WoodsModifier, Cover;
            public Hex? CoverBuilding;
            public int Score => (WoodsModifier ? 1 : 0) + (Cover ? 1 : 0);
            public int Key => WoodsCount * 4 + (WoodsModifier ? 2 : 0) + (Cover ? 1 : 0);
        }

        private static string ReadCell(BattlefieldMap map, Hex cell, Hex from, Hex to,
            long aEye, long bEye, bool submerged, bool canTakeCover, ref Interference state)
        {
            Tile target = map[to];
            Tile tile = map[cell];
            if (submerged && (tile.TerrainId != "water" || tile.WaterSurface != target.WaterSurface))
                return "Underwater line leaves the water feature.";
            if (submerged && (tile.Elevation >= tile.WaterSurface ||
                Intervenes(tile.Elevation, cell, from, to, aEye, bEye)))
                return "Underwater terrain blocks line of sight.";
            long solid = (long)tile.Elevation + tile.BuildingHeight;
            if (Intervenes(solid, cell, from, to, aEye, bEye))
                return tile.BuildingHeight > 0 ? "Intervening building." : "Intervening elevation.";
            if (canTakeCover && cell.Distance(to) == 1 && solid == (long)target.Elevation + 1 && aEye <= bEye)
            {
                state.Cover = true;
                if (tile.BuildingHeight > 0) state.CoverBuilding ??= cell;
            }
            if (tile.TerrainId == "woods" && Intervenes((long)tile.Elevation + 2, cell, from, to, aEye, bEye))
            {
                if (++state.WoodsCount >= 3) return "Three intervening woods hexes.";
                if (cell.Distance(from) > 1) state.WoodsModifier = true;
            }
            return null;
        }

        private static bool Intervenes(long height, Hex cell, Hex from, Hex to, long aEye, long bEye) =>
            (height >= aEye && height >= bEye) ||
            (cell.Distance(from) == 1 && height >= aEye) ||
            (cell.Distance(to) == 1 && height >= bEye);

        private static IEnumerable<Hex> Candidates(BattlefieldMap map, Hex from, Hex to)
        {
            var (ac, ar) = from.ToOffset();
            var (bc, br) = to.ToOffset();
            for (int row = Math.Max(0, Math.Min(ar, br) - 1); row <= Math.Min(map.Height - 1, Math.Max(ar, br) + 1); row++)
            for (int col = Math.Min(ac, bc); col <= Math.Max(ac, bc); col++)
            {
                var cell = Hex.FromOffset(col, row);
                if (!cell.Equals(from) && !cell.Equals(to)) yield return cell;
            }
        }

        // Clip the exact center line against all six half-planes of a flat-top hex.
        private static bool Clip(Hex hex, double x, double z, double dx, double dz, out bool edge, out bool point, out double middle)
        {
            var (cx, cz) = hex.ToPlane();
            double enter = 0, exit = 1;
            edge = point = false;
            middle = 0;
            for (int side = 0; side < 6; side++)
            {
                double angle = side * Math.PI / 3;
                double nx = Math.Sin(angle), nz = Math.Cos(angle);
                double limit = Apothem - ((x - cx) * nx + (z - cz) * nz);
                double slope = dx * nx + dz * nz;
                if (Math.Abs(slope) < EdgeTolerance)
                {
                    if (limit < -EdgeTolerance) return false;
                    if (Math.Abs(limit) < EdgeTolerance) edge = true;
                }
                else if (slope < 0) enter = Math.Max(enter, limit / slope);
                else exit = Math.Min(exit, limit / slope);
                if (enter - exit > EdgeTolerance) return false;
            }
            point = exit - enter < EdgeTolerance;
            middle = (enter + exit) * 0.5;
            return true;
        }
    }
}
