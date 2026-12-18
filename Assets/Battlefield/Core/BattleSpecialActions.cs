using System;
using System.Collections.Generic;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        private readonly Dictionary<UnitState, (UnitState Target, bool Hit)> designations = new();
        private readonly Dictionary<(UnitState Unit, int Weapon), int> artilleryUsed = new();
        private sealed class ArtilleryOrder
        {
            internal UnitState Attacker;
            internal int Weapon;
            internal ArtilleryPreview Shot;
            internal int Fired;
            internal bool AirborneLaunch;
            internal int SpotterModifier;
            internal int PriorShots;
            internal UnitState GuidedTarget;
            internal int Arrival => Fired + Shot.FlightTurns;
        }

        private readonly List<ArtilleryOrder> artillery = new();
        private readonly Dictionary<(UnitState Unit, int Weapon), (Hex Point, int Count, bool Locked)> rangedIn = new();
        private readonly Dictionary<(UnitState Unit, string Code), int> narcUsed = new();
        private readonly HashSet<UnitState> declinedSupport = new();
        private readonly HashSet<UnitState> switchedEcm = new();

        public bool CanSwitchEcm(UnitState unit) => Phase == TurnPhase.End && End == EndStep.Finish &&
            Conclusion == BattleConclusion.Ongoing && unit != null && roster.Owns(unit) && !switchedEcm.Contains(unit) &&
            (unit.Definition.Profile?.HasAnyAbility("ECM", "AECM", "WAT") == true && ElectronicRules.SuiteCount(unit) > 0);

        public bool SwitchEcm(UnitState unit, ElectronicMode mode)
        {
            if (!CanSwitchEcm(unit) || mode == unit.ElectronicMode || (uint)mode > (uint)ElectronicMode.Split ||
                mode == ElectronicMode.Split && ElectronicRules.SuiteCount(unit) != 2) return false;
            unit.ElectronicMode = mode;
            switchedEcm.Add(unit);
            Log($"{BattleDamage.Name(unit)} sets {mode}.");
            return true;
        }

        public bool CanScan(UnitState unit, UnitState target) => target != null && roster.Owns(target) &&
            unit != null && roster.Owns(unit) && ElectronicRules.CanScan(roster, unit, target);

        public bool CanUseSupplemental(UnitState unit) => Conclusion == BattleConclusion.Ongoing &&
            Phase == TurnPhase.Combat && unit != null && ActiveTeam == unit.Team && roster.Owns(unit) &&
            unit.CanAttack && unit.Movement != MovementMode.Sprint && Environment?.CanAttack(unit) != false &&
            !declinedSupport.Contains(unit);

        private bool HasTag(UnitState unit) => unit.Definition.Profile?.HasAnyAbility("TAG", "LTAG") == true;

        public bool CanTag(UnitState unit) => CanUseSupplemental(unit) && HasTag(unit) && !designations.ContainsKey(unit);

        public AttackPreview PreviewTag(UnitState unit, UnitState target)
        {
            if (!CanTag(unit) || target == null || target.Team == unit.Team || !roster.Owns(target))
                return AttackPreview.Unavailable("Select a legal TAG target.");
            if (spotted.TryGetValue(unit, out var prior) && prior != target ||
                artillerySpots.TryGetValue(unit, out var point) && !point.Equals(target.Position))
                return AttackPreview.Unavailable("Unit already spots another target.");
            var preview = CombatGeometry.Preview(roster.Map, unit, target, targetingOnly: true);
            int limit = unit.Definition.Profile.HasAbility("TAG") ? 12 : 3;
            return preview.Distance <= limit ? preview : AttackPreview.Unavailable("Target is beyond TAG range.");
        }

        public bool DeclareTag(UnitState unit, UnitState target)
        {
            var preview = PreviewTag(unit, target);
            if (!preview.Legal) return false;
            int first = CombatD6(), second = CombatD6();
            bool hit = first + second >= preview.Number;
            designations.Add(unit, (target, hit));
            spotted[unit] = target;
            Log($"{BattleDamage.Name(unit)} TAG {BattleDamage.Name(target)} (TN {preview.Number}): {first}+{second} " +
                (hit ? "designated." : "missed, target still spotted."));
            return true;
        }

        public bool? TagResult(UnitState unit, UnitState target) =>
            designations.TryGetValue(unit, out var designation) && designation.Target == target ? designation.Hit : null;

        private static int Beacons(UnitProfile profile, string code) =>
            profile.HasAbility(code) ? 1 : profile.RangeAbility(code, WeaponRange.Short).Points;

        private static readonly string[] BeaconTypes = { "CNARC", "SNARC", "INARC" };

        private string AvailableBeacon(UnitState unit, int distance)
        {
            if (distance > 12) return null;
            foreach (string code in BeaconTypes)
                if ((distance <= 3 || code != "CNARC") &&
                    Beacons(unit.Definition.Profile, code) > narcUsed.GetValueOrDefault((unit, code))) return code;
            return null;
        }

        public bool CanNarc(UnitState unit) => CanUseSupplemental(unit) && AvailableBeacon(unit, 0) != null;

        public AttackPreview PreviewNarc(UnitState unit, UnitState target)
        {
            if (!CanNarc(unit) || target == null || target.Team == unit.Team || !roster.Owns(target))
                return AttackPreview.Unavailable("Select a legal Narc target.");
            var preview = CombatGeometry.Preview(roster.Map, unit, target, targetingOnly: true);
            if (AvailableBeacon(unit, preview.Distance) == null)
                return AttackPreview.Unavailable("Target is beyond Narc range.");
            return preview;
        }

        public bool DeclareNarc(UnitState unit, UnitState target)
        {
            var preview = PreviewNarc(unit, target);
            if (!preview.Legal) return false;
            var key = (unit, AvailableBeacon(unit, preview.Distance));
            narcUsed[key] = narcUsed.GetValueOrDefault(key) + 1;
            int first = CombatD6(), second = CombatD6();
            bool hit = first + second >= preview.Number;
            if (hit) target.NarcMarkedBy = unit.Team;
            Log($"{BattleDamage.Name(unit)} Narc {BattleDamage.Name(target)} (TN {preview.Number}): {first}+{second} " +
                (hit ? "beacon attached." : "missed."));
            return true;
        }

        private AttackPreview ApplyDesignation(UnitState attacker, UnitState target, AttackPreview preview)
        {
            if (preview.Mode is WeaponMode.SemiGuidedLrm or WeaponMode.SemiGuidedIndirect)
                foreach (var entry in designations)
                    if (entry.Key.Team == attacker.Team && entry.Value.Target == target && entry.Value.Hit)
                        return preview.WithAmmunitionTolerance(2);
            return preview;
        }

        private AttackPreview ApplyNarc(UnitState unit, UnitState target, AttackPreview preview)
        {
            if (unit == null || target == null || preview.UsesMunitions || target.NarcMarkedBy != unit.Team ||
                ElectronicRules.Jamming(roster, unit.Team, target.Position, false) > 0)
                return preview;
            var profile = unit.Definition.Profile;
            return preview.Mode is WeaponMode.Indirect or WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles ||
                preview.Mode == WeaponMode.Direct && (profile.HasRatedAbility("IF") || profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM"))
                ? preview.WithNarcBonus() : preview;
        }

        public int ArtilleryRemaining(UnitState unit, int index)
        {
            if (!CanUseSupplemental(unit) || (uint)index >= unit.Definition.Artillery.Count) return 0;
            var key = (unit, index);
            var profile = unit.Definition.Artillery[index];
            return profile.Shots - artilleryUsed.GetValueOrDefault(key);
        }

        public bool HasSupportAction(UnitState unit)
        {
            if (!CanUseSupplemental(unit)) return false;
            if (CanTag(unit))
                foreach (var target in roster.Units)
                    if (target.Team != unit.Team && PreviewTag(unit, target).Legal) return true;
            if (CanNarc(unit))
                foreach (var target in roster.Units)
                    if (target.Team != unit.Team && PreviewNarc(unit, target).Legal) return true;
            for (int i = 0; i < unit.Definition.Artillery.Count; i++)
                if (ArtilleryRemaining(unit, i) > 0)
                {
                    var ammunition = unit.Definition.ArtilleryAmmunition;
                    bool alternate = ammunition != ArtilleryAmmo.Standard && CanUseArtilleryAmmunition(unit, i, ammunition);
                    for (int row = 0; row < roster.Map.Height; row++)
                    for (int col = 0; col < roster.Map.Width; col++)
                    {
                        var point = Hex.FromOffset(col, row);
                        if (PreviewArtillery(unit, i, point).Legal ||
                            alternate && PreviewArtillery(unit, i, point, ammunition: ammunition).Legal) return true;
                    }
                }
            return false;
        }

        public bool SkipSupport(UnitState unit) => CanUseSupplemental(unit) && declinedSupport.Add(unit);

        public bool CanUseArtilleryAmmunition(UnitState unit, int index, ArtilleryAmmo ammunition) =>
            ArtilleryRemaining(unit, index) > 0 && (ammunition == ArtilleryAmmo.Standard ||
                AlternateAmmunitionEnabled && !unit.Definition.Profile.IsInfantry && unit.Definition.ArtilleryAmmunition == ammunition &&
                unit.Definition.Artillery[index].SupportsAmmunition(ammunition));

        public ArtilleryPreview PreviewArtillery(UnitState unit, int index, Hex point, UnitState target = null,
            bool homing = false, ArtilleryAmmo ammunition = ArtilleryAmmo.Standard)
        {
            var map = roster.Map;
            if (ArtilleryRemaining(unit, index) <= 0 || !map.Contains(point))
                return new ArtilleryPreview("No available artillery at this point.");
            if (!CanUseArtilleryAmmunition(unit, index, ammunition) || homing && ammunition != ArtilleryAmmo.Standard)
                return new ArtilleryPreview("This artillery ammunition is unavailable.");
            var profile = unit.Definition.Artillery[index];
            int distance = unit.Position.Distance(point);
            var shooter = unit.Definition.Profile;
            if (homing && !profile.SupportsHoming) return new ArtilleryPreview("This weapon cannot fire homing rounds.");
            homing |= ammunition == ArtilleryAmmo.Copperhead;
            if (unit.Airborne && (!profile.SupportsHoming || target?.Airborne == true))
                return new ArtilleryPreview("Airborne artillery requires Arrow IV and a ground point.");
            var inner = unit.EffectiveWeaponDamage(new DamagePotential(profile.Damage, profile.Minimal));
            var outer = unit.EffectiveWeaponDamage(new DamagePotential(profile.OuterDamage));
            if (!inner.Present && !outer.Present) return new ArtilleryPreview("Weapon damage has disabled this artillery profile.");
            int flight = ArtilleryPreview.FlightTime(profile, distance);
            if (distance > profile.MaximumRange) return new ArtilleryPreview("Point lies outside the weapon range.");
            if (flight > 0 || homing)
            {
                if (target != null) return new ArtilleryPreview("Choose a point of impact.");
                var observer = !homing ? FindOffBoardSpotter(unit, point, firing: true) : null;
                var key = (unit, index);
                bool ranged = rangedIn.TryGetValue(key, out var prior) && prior.Point.Equals(point);
                int numberAtLaunch = homing ? 4 : OffBoardNumber(unit, observer, unit.Airborne) -
                    (ranged && observer != null ? prior.Count : 0);
                return new ArtilleryPreview(null, point, profile, ranged && prior.Locked && !homing ? 2 : numberAtLaunch,
                    distance, observer, inner, outer, flight, homing, ammunition);
            }
            if (shooter.HasFacing && !unit.HasSpa(PilotAbility.NaturalGrace) && !CombatGeometry.InArc(unit.Position, unit.Facing, point))
                return new ArtilleryPreview("Point lies outside the weapon range or firing arc.");
            if (target != null && (!roster.Owns(target) || target.Team == unit.Team || !target.Position.Equals(point)))
                return new ArtilleryPreview("Select a legal target.");
            var sight = CombatGeometry.Trace(map, unit.Position, point, attackerProfile: shooter, targetProfile: target?.Definition.Profile,
                attackerAltitude: unit.Altitude, targetAltitude: target?.Altitude, targetPoint: target == null);
            if (sight.Underwater) return new ArtilleryPreview("Artillery cannot fire underwater.");
            UnitState spotter = null;
            int indirect = 0;
            if (sight.BlockedBy != null || unit.Airborne)
            {
                if (target != null) return new ArtilleryPreview("Indirect artillery must target a point.");
                int best = int.MaxValue;
                foreach (var other in roster.Units)
                {
                    if (other == unit || other.Team != unit.Team || !other.CanAttack || other.Movement == MovementMode.Sprint ||
                        other.Position.Distance(point) > 21 || !CanSpot(other, point)) continue;
                    var view = CombatGeometry.Trace(map, other.Position, point, attackerProfile: other.Definition.Profile,
                        attackerAltitude: other.Altitude, targetPoint: true);
                    if (view.BlockedBy != null) continue;
                    int value = IndirectArtilleryModifier(other, point) + (view.Woods ? 1 : 0);
                    if (value >= best) continue;
                    best = value;
                    sight = view;
                    spotter = other;
                }
                if (spotter == null) return new ArtilleryPreview("Indirect artillery needs a friendly spotter.");
                indirect = IndirectArtilleryModifier(spotter, point);
            }
            int bracket = (int)CombatGeometry.RangeOf(distance) * 2;
            int number = shooter.Skill + unit.WeaponAttackPenalty + shooter.FireControlPenalty +
                CombatGeometry.AttackerMovementModifier(unit) + (profile.IsCannon ? bracket : Math.Max(4, bracket)) + 1 +
                (unit.Airborne ? 1 : 0) + (shooter.HasAbility("SHLD") ? 1 : 0) + indirect +
                (sight.Woods ? 1 : 0) + (sight.Cover ? 1 : 0) + (target == null ? 0 : CombatGeometry.TargetModifier(target)) -
                (spotter != null && unit.HasSpa(PilotAbility.ObliqueArtilleryman) ? 1 : 0);
            number += sight.Smoke + (Environment?.AttackModifier(map, unit, unit.Position, point, weapon: true) ?? 0);
            return new ArtilleryPreview(null, point, profile, number, distance, spotter, inner, outer, ammunition: ammunition);
        }

        private readonly Dictionary<UnitState, Hex> artillerySpots = new();

        private bool CanSpot(UnitState unit, Hex point)
        {
            if (spotted.TryGetValue(unit, out var target)) return target.Position.Equals(point);
            if (artillerySpots.TryGetValue(unit, out var prior)) return prior.Equals(point);
            return !HasWeaponDeclaration(unit);
        }

        private int IndirectArtilleryModifier(UnitState spotter, Hex point)
        {
            int range = spotter.Definition.Profile.HasAbility("TAG") ? 12 : spotter.Definition.Profile.HasAbility("LTAG") ? 3 : 0;
            bool? tag = designations.TryGetValue(spotter, out var paint) && paint.Target.Position.Equals(point) ? paint.Hit : null;
            return 1 + (tag == true ? 0 : CombatGeometry.AttackerMovementModifier(spotter) +
                (tag == false || HasWeaponDeclaration(spotter) && !spotter.HasSpa(PilotAbility.ForwardObserver) ? 1 : 0)) -
                (range > 0 && spotter.Position.Distance(point) <= range ? 1 : 0);
        }

        private UnitState FindOffBoardSpotter(UnitState shooter, Hex point, bool firing)
        {
            UnitState best = null;
            int bestModifier = 0;
            foreach (var unit in roster.Units)
            {
                if (unit == shooter || unit.Team != shooter.Team || !unit.CanAttack || unit.Movement == MovementMode.Sprint ||
                    (firing && (!CanSpot(unit, point) || !unit.HasSpa(PilotAbility.ForwardObserver) && artillery.Exists(order =>
                        order.Fired == Number && order.Shot.OffBoard && order.Shot.Spotter == unit)))) continue;
                var sight = CombatGeometry.Trace(roster.Map, unit.Position, point, attackerProfile: unit.Definition.Profile,
                    attackerAltitude: unit.Altitude, targetPoint: true);
                if (sight.BlockedBy != null) continue;
                int modifier = OffBoardSpotterModifier(unit);
                if (best != null && modifier >= bestModifier) continue;
                best = unit;
                bestModifier = modifier;
            }
            return best;
        }

        private int OffBoardNumber(UnitState shooter, UnitState spotter, bool airborne) =>
            shooter.Definition.Profile.Skill + 7 + OffBoardSpotterModifier(spotter) + (airborne ? 1 : 0) +
                (shooter.MagneticPulseActive ? 1 : 0) - (shooter.HasSpa(PilotAbility.ObliqueArtilleryman) ? 1 : 0);

        private int OffBoardSpotterModifier(UnitState unit)
        {
            if (unit == null) return 0;
            int sensor = ElectronicRules.ProbeRadius(unit) > 0 ? 2 : unit.Definition.Profile.HasAbility("RCN") ? 1 : 0;
            return -1 - sensor + (HasWeaponDeclaration(unit) && !unit.HasSpa(PilotAbility.ForwardObserver) ? 1 : 0);
        }

        public bool DeclareArtillery(UnitState unit, int index, Hex point, UnitState target = null,
            bool homing = false, ArtilleryAmmo ammunition = ArtilleryAmmo.Standard)
        {
            var preview = PreviewArtillery(unit, index, point, target, homing, ammunition);
            if (!preview.Legal) return false;
            homing = preview.Homing;
            var key = (unit, index);
            artilleryUsed[key] = artilleryUsed.GetValueOrDefault(key) + 1;
            int priorShots = 0;
            if (!preview.OffBoard || homing) rangedIn.Remove(key);
            if (preview.OffBoard && !homing)
            {
                bool same = rangedIn.TryGetValue(key, out var prior) && prior.Point.Equals(point);
                priorShots = same ? prior.Count : 0;
                rangedIn[key] = (point, priorShots + 1, same && prior.Locked);
            }
            artillery.Add(new ArtilleryOrder { Attacker = unit, Weapon = index, Shot = preview, Fired = Number,
                AirborneLaunch = unit.Airborne,
                PriorShots = priorShots, SpotterModifier = preview.OffBoard ? OffBoardSpotterModifier(preview.Spotter) :
                    preview.Spotter == null ? 0 : IndirectArtilleryModifier(preview.Spotter, point) });
            if (preview.Spotter != null) artillerySpots[preview.Spotter] = point;
            Log($"{ArtilleryName(preview)} at {point.ToOffset()}, " +
                $"impact turn {Number + preview.FlightTurns} (TN {preview.Number}) — {BattleDamage.Name(unit)}.");
            return true;
        }

        public bool CanGuideHoming(UnitState unit) => unit != null && Phase == TurnPhase.Combat && ActiveTeam == unit.Team &&
            artillery.Exists(order => order.Attacker.Team == unit.Team && order.Shot.Homing && order.Arrival == Number &&
                order.GuidedTarget == null);

        public bool CanGuideHoming(UnitState unit, UnitState target) => CanGuideHoming(unit) && target != null &&
            artillery.Exists(entry => entry.Attacker.Team == unit.Team && entry.Shot.Homing && entry.Arrival == Number &&
                entry.GuidedTarget == null && EligiblePaint(entry, target));

        public bool GuideHoming(UnitState unit, UnitState target)
        {
            if (!CanGuideHoming(unit, target)) return false;
            var order = artillery.Find(entry => entry.Attacker.Team == unit.Team && entry.Shot.Homing && entry.Arrival == Number &&
                entry.GuidedTarget == null && EligiblePaint(entry, target));
            if (order == null) return false;
            order.GuidedTarget = target;
            Log($"{ArtilleryName(order.Shot)} guided to {BattleDamage.Name(target)}.");
            return true;
        }

        private bool EligiblePaint(ArtilleryOrder order, UnitState target) =>
            target != null && roster.Owns(target) && !target.IsDestroyed && target.Team != order.Attacker.Team &&
            (!order.AirborneLaunch || !target.Airborne) && target.Position.Distance(order.Shot.Point) <= 21 &&
            designations.Any(tag => tag.Key.Team == order.Attacker.Team && tag.Value.Hit && tag.Value.Target == target);

        private static string ArtilleryName(ArtilleryPreview shot) => shot.Ammunition != ArtilleryAmmo.Standard
            ? $"{shot.Profile.Code} {shot.Ammunition}" : shot.Homing ? $"{shot.Profile.Code} homing" : shot.Profile.Code;

        private bool HasUnguidedChoice(Team side)
        {
            foreach (var entry in artillery)
                if (entry.Attacker.Team == side && entry.Shot.Homing && entry.Arrival == Number &&
                    entry.GuidedTarget == null && roster.Units.Count(target => EligiblePaint(entry, target)) > 1) return true;
            return false;
        }

        private void ResolveArtillery(Team side)
        {
            foreach (var entry in artillery)
            {
                if (entry.Attacker.Team != side) continue;
                var shot = entry.Shot;
                var key = (entry.Attacker, entry.Weapon);
                if (entry.Fired == Number && shot.OffBoard && !shot.Homing)
                    entry.Shot = shot.WithNumber(OffBoardNumber(entry.Attacker, shot.Spotter, entry.AirborneLaunch));
                if (entry.Arrival != Number) continue;
                if (shot.Homing)
                {
                    var target = entry.GuidedTarget ?? roster.Units.FirstOrDefault(candidate => EligiblePaint(entry, candidate));
                    if (target == null)
                    {
                        Log($"{ArtilleryName(shot)} arrives on turn {Number} without a TAG designation.");
                        continue;
                    }
                    int homingFirst = CombatD6(), homingSecond = CombatD6();
                    bool homingHit = homingFirst + homingSecond >= 4;
                    Log($"{ArtilleryName(shot)} arrives on turn {Number}: {homingFirst}+{homingSecond} vs TN 4, " +
                        (homingHit ? $"hit {BattleDamage.Name(target)}." : "missed without scatter."));
                    if (homingHit)
                    {
                        ArtilleryImpact?.Invoke(target.Position, 0);
                        damage.RecordArtillery(target, shot.Inner.Points, homingFirst == 6 && homingSecond == 6,
                            area: false, combatDie: CombatD6);
                    }
                    continue;
                }
                bool locked = shot.OffBoard && rangedIn.TryGetValue(key, out var prior) && prior.Point.Equals(shot.Point) && prior.Locked;
                if (shot.OffBoard && entry.PriorShots > 0 && FindOffBoardSpotter(entry.Attacker, shot.Point, firing: false) != null)
                    shot = shot.WithNumber(shot.Number - entry.PriorShots);
                else if (!shot.OffBoard && shot.Spotter != null)
                    shot = shot.WithNumber(shot.Number - entry.SpotterModifier + IndirectArtilleryModifier(shot.Spotter, shot.Point));
                int first = locked ? 0 : CombatD6(), second = locked ? 0 : CombatD6();
                bool hit = locked || first + second >= shot.Number;
                if (hit && shot.OffBoard && rangedIn.TryGetValue(key, out var previous) && previous.Point.Equals(shot.Point))
                    rangedIn[key] = (previous.Point, previous.Count, true);
                Hex impact = hit ? shot.Point : shot.Scatter(first + second, (HexDirection)(CombatD6() - 1));
                Log($"{ArtilleryName(shot)} impact turn {Number}: " + (locked ? "ranged in" : $"{first}+{second} vs TN {shot.Number}") +
                    $", {(hit ? "hit" : "scatter")} at {impact.ToOffset()}.");
                if (!roster.Map.Contains(impact)) continue;
                ArtilleryImpact?.Invoke(impact, shot.Radius);
                if (shot.Ammunition != ArtilleryAmmo.Standard)
                {
                    EnvironmentalBlast(impact, shot.Radius, shot.Inner.Points, shot.Outer.Points);
                    foreach (var target in roster.Units)
                    {
                        if (shot.Ammunition == ArtilleryAmmo.Flechette && target.Definition.Profile.Kind != UnitKind.ConventionalInfantry)
                            continue;
                        var rating = shot.DamageAt(target.Position.Distance(impact));
                        int points = rating.Minimal && CombatD6() >= 4 ? 1 : rating.Points;
                        damage.RecordArtillery(target, points, hit && first == 6 && second == 6);
                    }
                    continue;
                }
                int inner = shot.Inner.Minimal ? (CombatD6() >= 4 ? 1 : 0) : shot.Inner.Points;
                int outer = shot.Outer.Minimal ? (CombatD6() >= 4 ? 1 : 0) : shot.Outer.Points;
                EnvironmentalBlast(impact, shot.Radius, inner, outer);
                foreach (var target in roster.Units)
                {
                    int distance = target.Position.Distance(impact);
                    if (distance > shot.Profile.Radius) continue;
                    damage.RecordArtillery(target, distance < 2 ? inner : outer, hit && first == 6 && second == 6);
                }
            }
            artillery.RemoveAll(entry => entry.Attacker.Team == side && entry.Arrival == Number);
        }

        private int SpottingPenalty(UnitState unit) =>
            (spotted.ContainsKey(unit) || artillerySpots.ContainsKey(unit)) &&
                !(designations.TryGetValue(unit, out var tag) && tag.Hit) ? 1 : 0;

        private void ResetSpecialActions()
        {
            designations.Clear();
            narcUsed.Clear();
            artilleryUsed.Clear();
            artillerySpots.Clear();
            declinedSupport.Clear();
            switchedEcm.Clear();
        }
    }
}
