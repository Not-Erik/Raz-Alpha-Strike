using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    [Serializable]
    public sealed class CombinedArmsWeights
    {
        public float externalHeat = 0.55f, disruption = 0.5f, friendlyFire = 3f, artilleryReserve = 0.5f;
        public float physicalRisk = 1.5f, physicalMargin = 0.35f, electronics = 0.3f, transport = 0.55f;
        public float supportThreshold = 0.22f;
        public int artilleryPoints = 8, physicalApproaches = 12;
    }

    public sealed class CombinedArmsAi
    {
        private static readonly TransportBay[] Bays = { TransportBay.Infantry, TransportBay.External, TransportBay.Mech };
        private readonly CombinedArmsWeights weights;
        private readonly AiDepth depth;
        public CombinedArmsAi(CombinedArmsWeights weights = null, AiDifficulty difficulty = AiDifficulty.Normal)
        {
            this.weights = weights ?? new CombinedArmsWeights();
            depth = AiDepth.For(difficulty);
        }

        public enum SupportKind { None, Tag, Narc, Artillery, Guide }

        public readonly struct SupportOrder
        {
            public readonly SupportKind Kind;
            public readonly UnitState Actor, Target;
            public readonly ArtilleryPreview Shot;
            public readonly double Utility;
            private readonly int weapon;

            internal SupportOrder(SupportKind kind, UnitState actor, UnitState target, double utility,
                int weapon = 0, ArtilleryPreview shot = default)
            {
                Kind = kind; Actor = actor; Target = target; Utility = utility; this.weapon = weapon; Shot = shot;
            }

            public bool Commit(BattleTurn turn) => Kind switch
            {
                SupportKind.Tag => turn.DeclareTag(Actor, Target),
                SupportKind.Narc => turn.DeclareNarc(Actor, Target),
                SupportKind.Artillery => turn.DeclareArtillery(Actor, weapon, Shot.Point, Target,
                    Shot.Homing && Shot.Ammunition == ArtilleryAmmo.Standard, Shot.Ammunition),
                SupportKind.Guide => turn.GuideHoming(Actor, Target),
                _ => false
            };

            public override string ToString() => Kind == SupportKind.Artillery
                ? $"{Shot.Profile.Code} {Shot.Ammunition}{(Shot.Homing ? " homing" : "")} {Shot.Point.ToOffset()} (TN {Shot.Number}, impact +{Shot.FlightTurns}, spotter {Shot.Spotter?.Definition.DisplayName ?? "none"})"
                : $"{Kind} → {Target?.Definition.DisplayName}";
        }

        public SupportOrder ChooseSupport(BattleTurn turn, UnitState actor, MovementPersonality personality,
            bool log, out string decision, Func<UnitState, bool> visible = null, bool designationOnly = false,
            Func<Hex, bool> protectedSite = null)
        {
            decision = null;
            if (!turn.CanUseSupplemental(actor)) return default;
            using var performance = AiProfile.Measure(AiOperation.Support);
            using var sightCache = CombatGeometry.CacheSight(turn.Roster.Map);
            var profile = actor.Definition.Profile;
            if (profile == null || !turn.CanTag(actor) && (designationOnly ||
                !turn.CanNarc(actor) && actor.Definition.Artillery.Count == 0)) return default;
            var timer = log ? Stopwatch.StartNew() : null;
            var friends = new List<UnitState>();
            var targets = new List<UnitState>();
            foreach (var unit in turn.Roster.Units)
            {
                if (unit == actor || unit.Carrier != null || unit.IsDestroyed || unit.Definition.Profile == null) continue;
                if (unit.Team == actor.Team) friends.Add(unit);
                else if (visible == null || visible(unit)) targets.Add(unit);
            }
            var best = default(SupportOrder);
            var runnerUp = default(SupportOrder);
            double caution = Caution(personality) * depth.Risk;
            bool canTag = turn.CanTag(actor), canNarc = !designationOnly && turn.CanNarc(actor);
            int tagRange = profile.HasAbility("TAG") ? 12 : 3;
            var consumers = new List<UnitState>(4);
            if (canTag)
                foreach (var ally in friends)
                {
                    if (!turn.IsCombatAttacker(ally) || !ally.Definition.Profile.HasRatedAbility("IF") &&
                        (ally.Definition.Munitions != SpecialMunitions.SemiGuided || !ally.Definition.Profile.HasRatedAbility("LRM"))) continue;
                    consumers.Add(ally);
                }
            var designations = new List<(UnitState Target, AttackPreview Preview, double Priority)>(8);
            foreach (var target in targets)
            {
                if (canTag && actor.Position.Distance(target.Position) <= tagRange)
                {
                    var tag = turn.PreviewTag(actor, target);
                    if (tag.Legal && turn.TagResult(actor, target) == null)
                    {
                        double priority = tag.PointHitChance + (turn.HasAiHomingAim(actor.Team, target) ? 2 : 0);
                        int slot = designations.FindIndex(entry => priority > entry.Priority);
                        if (slot < 0) slot = designations.Count;
                        if (slot < 8)
                        {
                            designations.Insert(slot, (target, tag, priority));
                            if (designations.Count > 8) designations.RemoveAt(8);
                        }
                    }
                }
                if (!canNarc || target.NarcMarkedBy == actor.Team) continue;
                var narc = turn.PreviewNarc(actor, target);
                if (!narc.Legal || target.SelfJammed || ElectronicRules.Jamming(turn.Roster, actor.Team, target.Position, false) > 0) continue;
                int missileUsers = 0;
                foreach (var ally in friends)
                    if (ally.CanAttack && (ally.Definition.Profile.HasRatedAbility("IF") ||
                        ally.Definition.Profile.HasRatedAbility("SRM") || ally.Definition.Profile.HasRatedAbility("LRM"))) missileUsers++;
                Try(new SupportOrder(SupportKind.Narc, actor, target, narc.PointHitChance * Math.Min(1.4, missileUsers * 0.38) - 0.12));
            }
            foreach (var entry in designations)
            {
                var target = entry.Target;
                double value = turn.HasAiHomingAim(actor.Team, target) ? 2 : 0;
                int evaluated = 0;
                foreach (var ally in consumers)
                {
                    if (ally.Position.Distance(target.Position) > 21) continue;
                    if (evaluated++ == 4) break;
                    var indirect = turn.PreviewAttack(ally, target, 0, mode: WeaponMode.Indirect, spotter: actor);
                    if (indirect.Legal) value += 0.25 + indirect.Damage.Points * 0.17;
                    if (ally.Definition.Munitions != SpecialMunitions.SemiGuided) continue;
                    var semi = turn.PreviewAttack(ally, target, 0, mode: WeaponMode.SemiGuidedLrm);
                    if (!semi.Legal) semi = turn.PreviewAttack(ally, target, 0, mode: WeaponMode.SemiGuidedIndirect, spotter: actor);
                    if (semi.Legal) value += semi.Damage.Points * 0.24;
                }
                Try(new SupportOrder(SupportKind.Tag, actor, target, value * entry.Preview.PointHitChance));
            }

            if (!designationOnly && actor.Definition.Artillery.Count > 0 && targets.Count > 0)
            {
                friends.Add(actor);
                var homingOpportunity = new Dictionary<(UnitState, bool), double>();
                // Dense clusters and nearby enemies supply a bounded set of aim points.
                var aim = new List<(UnitState Target, double Priority)>();
                foreach (var target in targets)
                {
                    double priority = 1.0 / (1 + actor.Position.Distance(target.Position));
                    foreach (var other in targets)
                        if (other != target && other.Position.Distance(target.Position) <= 2) priority += 0.25;
                    aim.Add((target, priority));
                }
                aim.Sort((a, b) =>
                {
                    int order = b.Priority.CompareTo(a.Priority);
                    if (order != 0) return order;
                    order = a.Target.Position.Q.CompareTo(b.Target.Position.Q);
                    return order != 0 ? order : a.Target.Position.R.CompareTo(b.Target.Position.R);
                });
                for (int index = 0; index < actor.Definition.Artillery.Count; index++)
                {
                    int remaining = turn.ArtilleryRemaining(actor, index);
                    if (remaining <= 0 || turn.HasAiArtilleryLaunch(actor, index)) continue;
                    for (int point = 0; point < Math.Min(aim.Count, depth.Count(weights.artilleryPoints, 1, 16)); point++)
                    {
                        var target = aim[point].Target;
                        var hex = target.Position;
                        Evaluate(index, turn.PreviewArtillery(actor, index, hex), null);
                        Evaluate(index, turn.PreviewArtillery(actor, index, hex, target), target);
                        Evaluate(index, turn.PreviewArtillery(actor, index, hex, homing: true), null);
                        var ammo = actor.Definition.ArtilleryAmmunition;
                        if (ammo is not (ArtilleryAmmo.Standard or ArtilleryAmmo.Illumination) &&
                            turn.CanUseArtilleryAmmunition(actor, index, ammo))
                            Evaluate(index, turn.PreviewArtillery(actor, index, hex, ammunition: ammo), null);
                    }

                    void Evaluate(int weapon, ArtilleryPreview shot, UnitState direct)
                    {
                        if (!shot.Legal) return;
                        double expected;
                        if (shot.Homing)
                        {
                            double opportunity = 0;
                            foreach (var target in targets)
                            {
                                if (actor.Airborne && target.Airborne || target.Position.Distance(shot.Point) > 21) continue;
                                bool delayed = shot.FlightTurns > 0;
                                if (!homingOpportunity.TryGetValue((target, delayed), out double designation))
                                {
                                    foreach (var ally in friends)
                                    {
                                        if (!delayed && turn.TagResult(ally, target) == true) { designation = 1; break; }
                                        if (ally.Position.Distance(target.Position) > 12) continue;
                                        var paint = delayed && ally.CanAttack ? turn.PreviewTagGeometry(ally, target) :
                                            turn.PreviewTag(ally, target);
                                        designation = Math.Max(designation, paint.PointHitChance);
                                    }
                                    homingOpportunity.Add((target, delayed), designation);
                                }
                                opportunity = Math.Max(opportunity, designation * Math.Min(Health(target), shot.Inner.Points));
                            }
                            expected = opportunity * shot.HitChance;
                        }
                        else expected = BlastValue(turn, shot, targets, friends, caution, protectedSite);
                        double utility = expected / (1 + 0.65 * shot.FlightTurns) - weights.artilleryReserve / Math.Sqrt(remaining);
                        Try(new SupportOrder(SupportKind.Artillery, actor, direct, utility, weapon, shot));
                    }
                }
            }
            if (timer != null)
                decision = FormattableString.Invariant($"AI support: {best} {best.Utility:F2}; alternative {runnerUp} {runnerUp.Utility:F2}; {timer.Elapsed.TotalMilliseconds:F2} ms.");
            return best;

            void Try(SupportOrder option)
            {
                if (option.Utility > Math.Max(weights.supportThreshold, best.Utility))
                {
                    runnerUp = best;
                    best = option;
                }
                else if (option.Utility > runnerUp.Utility) runnerUp = option;
            }
        }

        private double BlastValue(BattleTurn turn, ArtilleryPreview shot, List<UnitState> enemies, List<UnitState> allies, double caution,
            Func<Hex, bool> protectedSite)
        {
            double total = 0;
            var impacts = new Dictionary<(Hex, int), double>();
            var protectedBuildings = protectedSite == null ? Array.Empty<BattlefieldBuilding>() :
                turn.Roster.Map.Buildings.Where(building => !building.Collapsed && building.Footprint.Any(protectedSite)).ToArray();
            for (int roll = 2; roll <= 12; roll++)
            {
                double odds = (6 - Math.Abs(7 - roll)) / 36.0;
                if (roll >= shot.Number) total += odds * Impact(shot.Point, shot.DirectTargetLevel);
                else for (int direction = 0; direction < 6; direction++)
                    total += odds / 6 * Impact(shot.Scatter(roll, (HexDirection)direction), null);
            }
            return total;

            double Impact(Hex point, int? level)
            {
                var map = turn.Roster.Map;
                if (!map.Contains(point)) return 0;
                int surface = level ?? VtolRoutes.Surface(map[point]);
                if (!impacts.TryGetValue((point, surface), out double value))
                {
                    value = Points(enemies) - weights.friendlyFire * caution * Points(allies);
                    foreach (var building in protectedBuildings)
                    {
                        int ring = building.Footprint.Min(hex => hex.Distance(point));
                        var damage = shot.DamageAt(ring);
                        value -= weights.friendlyFire * caution * Math.Min(building.Cf, damage.Points + (damage.Minimal ? 0.5 : 0));
                    }
                    impacts.Add((point, surface), value);
                }
                return value;

                double Points(List<UnitState> units)
                {
                    double damage = 0;
                    foreach (var unit in units)
                    {
                        if (shot.Ammunition == ArtilleryAmmo.Flechette && unit.Definition.Profile.Kind != UnitKind.ConventionalInfantry) continue;
                        int ring = BattleTurn.BlastRing(map, point, surface, unit, shot.Radius);
                        if (ring > shot.Radius) continue;
                        var rating = shot.DamageAt(ring);
                        damage += Math.Min(Health(unit), rating.Points + (rating.Minimal ? 0.5 : 0));
                    }
                    return damage;
                }
            }
        }

        public SupportOrder ChooseHoming(BattleTurn turn, Team team)
        {
            var best = default(SupportOrder);
            var actor = FindGuide();
            if (actor == null) return best;
            foreach (var target in turn.Roster.Units)
            {
                if (!turn.CanGuideHoming(actor, target)) continue;
                double remaining = Health(target) - turn.ForecastHomingDamage(team, target, alreadyGuided: true);
                double value = Math.Min(Math.Max(0, remaining), turn.ForecastHomingDamage(team, target, alreadyGuided: false));
                if (target.CanAttack) value *= 1.15;
                if (best.Kind == SupportKind.None || value > best.Utility)
                    best = new SupportOrder(SupportKind.Guide, actor, target, value);
            }
            return best;

            UnitState FindGuide()
            {
                foreach (var unit in turn.Roster.Units)
                    if (unit.Team == team && turn.CanGuideHoming(unit)) return unit;
                return null;
            }
        }

        internal static double Caution(MovementPersonality personality) => personality switch
        {
            MovementPersonality.Aggressive => 0.7,
            MovementPersonality.Defensive => 1.4,
            _ => 1
        };

        private static int Health(UnitState unit) => (int)Math.Min(int.MaxValue, (long)unit.Readout.Armor + unit.Readout.Structure);

        internal static double TerrainRisk(BattlefieldMap map, Hex hex) =>
            ((map.Environment?.At(hex) ?? EnvironmentalHex.None) & (EnvironmentalHex.Fire | EnvironmentalHex.CorrosivePool)) != 0
                ? 3 : map[hex].TerrainId switch
                {
                    "magma-liquid" or "quicksand" or "water" => 2,
                    "thin-ice" or "magma-crust" => 1,
                    _ => 0
                };

        public bool TryDisembark(BattleTurn turn, out string decision)
        {
            decision = null;
            if (turn.DismountCarrier is not { } carrier || turn.FollowingDismount != null) return false;
            UnitState chosen = null;
            Hex destination = default;
            double best = 0;
            var map = turn.Roster.Map;
            foreach (var passenger in carrier.Passengers)
            for (int side = 0; side < 6; side++)
            {
                var hex = carrier.Position.Neighbor((HexDirection)side);
                if (!turn.CanDisembark(passenger, hex)) continue;
                int nearest = NearestEnemy(turn.Roster, passenger.Team, hex);
                double hazard = TerrainRisk(map, hex);
                double value = 8 - nearest - hazard * 2 +
                    (map[hex].TerrainId is "woods" or "light-woods" or "heavy-woods" or "ultra-heavy-woods" ? 0.7 : 0);
                if (value <= best) continue;
                best = value; chosen = passenger; destination = hex;
            }
            if (chosen == null || !turn.Disembark(chosen, destination)) return false;
            decision = FormattableString.Invariant($"Unload {chosen.Definition.DisplayName} at {destination.ToOffset()}, safety/contact utility {best:F2}.");
            return true;
        }

        internal static int NearestEnemy(UnitRoster roster, Team team, Hex hex)
        {
            int nearest = 99;
            foreach (var unit in roster.Units)
                if (unit.Team != team && !unit.IsDestroyed && unit.Carrier == null && !unit.Withdrawn)
                    nearest = Math.Min(nearest, hex.Distance(unit.Position));
            return nearest;
        }

        internal static bool FindBoarding(BattleTurn turn, MovementPlan plan, Hex destination,
            IReadOnlyList<UnitState> carriers, out UnitState carrier, out TransportBay bay)
        {
            carrier = null;
            bay = default;
            if (!plan.Destination.Equals(destination) && !plan.LockFinalWaypoint(destination)) return false;
            foreach (var candidate in carriers)
                foreach (var available in Bays)
                    if (turn.CanEmbark(plan, candidate, available))
                    {
                        carrier = candidate;
                        bay = available;
                        return true;
                    }
            if (!destination.Equals(plan.Unit.Position) && plan.CanUndo) plan.UndoFinalWaypoint();
            return false;
        }

        public bool TryElectronicMode(BattleTurn turn, UnitState unit, bool log, out string decision)
        {
            decision = null;
            if (!turn.CanSwitchEcm(unit) && !turn.CanToggleStealth(unit)) return false;
            var profile = unit.Definition.Profile;
            int radius = ElectronicRules.CoverageRadius(unit);
            double network = 0, enemyNetwork = 0, nearbyFire = 0;
            foreach (var other in turn.Roster.Units)
            {
                if (other == unit || !ElectronicRules.Online(other) || other.Definition.Profile == null) continue;
                int distance = unit.Position.Distance(other.Position);
                if (other.Team == unit.Team)
                {
                    if (distance <= radius && !string.IsNullOrEmpty(other.Definition.Network) &&
                        ElectronicRules.Jamming(turn.Roster, unit.Team, other.Position, false) > 0) network++;
                    continue;
                }
                if (distance <= radius && (!string.IsNullOrEmpty(other.Definition.Network) ||
                    ElectronicRules.ProbeRadius(other) > 0 || ElectronicRules.SuiteCount(other) > 0)) enemyNetwork++;
                if (distance <= 12 && other.CanAttack) nearbyFire += distance <= 3 ? 0.5 : 1;
            }
            bool ownNetwork = !string.IsNullOrEmpty(unit.Definition.Network);
            if (ownNetwork && ElectronicRules.Jamming(turn.Roster, unit.Team, unit.Position, false) > 0) network++;
            var mode = network > 0 && enemyNetwork > 0 && ElectronicRules.SuiteCount(unit) == 2 ? ElectronicMode.Split :
                network > enemyNetwork ? ElectronicMode.Eccm : ElectronicMode.Ecm;
            bool stealth = nearbyFire > (ownNetwork ? 1 : 0) + Math.Min(2, network + enemyNetwork) * 0.75;
            bool changed = unit.StealthEnabled != stealth && turn.CanToggleStealth(unit) && turn.ToggleStealth(unit);
            if (turn.CanSwitchEcm(unit) && unit.ElectronicMode != mode) changed |= turn.SwitchEcm(unit, mode);
            if (changed && log) decision = FormattableString.Invariant(
                $"AI electronics: {profile.Variant}, mode {unit.ElectronicMode}, active STL {unit.StealthActive}, jammed friendly links {network}, hostile electronics {enemyNetwork}, exposure {nearbyFire}.");
            return changed;
        }
    }
}
