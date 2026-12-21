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
            internal UnitState GuidedTarget, DirectTarget;
            internal int Defense;
            internal int Arrival => Fired + Shot.FlightTurns;
        }

        private readonly List<ArtilleryOrder> artillery = new();
        private readonly Dictionary<(UnitState Unit, int Weapon), (Hex Point, int Count, bool Locked)> rangedIn = new();
        private readonly Dictionary<(UnitState Unit, string Code), int> narcUsed = new();
        private readonly HashSet<UnitState> declinedSupport = new();
        private readonly HashSet<UnitState> switchedEcm = new();

        public bool CanSwitchEcm(UnitState unit) => Phase == TurnPhase.End && End == EndStep.Finish &&
            Conclusion == BattleConclusion.Ongoing && unit != null && roster.Owns(unit) && !unit.SelfJammed && !switchedEcm.Contains(unit) &&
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

        public bool CanUseSupplemental(UnitState unit) => combatWork == null && PendingCombatReaction == null && Conclusion == BattleConclusion.Ongoing &&
            Phase == TurnPhase.Combat && unit != null && ActiveTeam == unit.Team && roster.Owns(unit) &&
            unit.CanAttack && !unit.DiggingIn && unit.Movement != MovementMode.Sprint && Environment?.CanAttack(unit) != false &&
            !declinedSupport.Contains(unit);

        private bool HasTag(UnitState unit) => unit.Definition.Profile?.HasAnyAbility("TAG", "LTAG") == true;

        public bool CanTag(UnitState unit) => CanUseSupplemental(unit) && Mission?.AllowsWeapons(unit) != false &&
            HasTag(unit) && !designations.ContainsKey(unit);

        public AttackPreview PreviewTag(UnitState unit, UnitState target)
        {
            if (!CanTag(unit) || target == null || target.Team == unit.Team || !roster.Owns(target))
                return AttackPreview.Unavailable("Select a legal TAG target.");
            if (spotted.TryGetValue(unit, out var prior) && prior != target ||
                artillerySpots.TryGetValue(unit, out var point) && !point.Equals(target.Position))
                return AttackPreview.Unavailable("Unit already spots another target.");
            return PreviewTagGeometry(unit, target);
        }

        internal AttackPreview PreviewTagGeometry(UnitState unit, UnitState target)
        {
            int limit = unit.Definition.Profile.HasAbility("TAG") ? 12 : unit.Definition.Profile.HasAbility("LTAG") ? 3 : 0;
            return limit > 0 && unit.Position.Distance(target.Position) <= limit
                ? CombatGeometry.Preview(roster.Map, unit, target, targetingOnly: true)
                : AttackPreview.Unavailable("Target is beyond TAG range.");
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
                (hit ? "designated." : "missed, target still spotted."), detail: AttackAudit.TargetNumber(preview));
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

        public bool CanNarc(UnitState unit) => CanUseSupplemental(unit) && Mission?.AllowsWeapons(unit) != false && AvailableBeacon(unit, 0) != null;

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
                (hit ? "beacon attached." : "missed."), detail: AttackAudit.TargetNumber(preview) + $" Beacon: {key.Item2}.");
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
            if (unit == null || target == null || preview.UsesMunitions || target.NarcMarkedBy != unit.Team || target.SelfJammed ||
                ElectronicRules.Jamming(roster, unit.Team, target.Position, false) > 0)
                return preview;
            var profile = unit.Definition.Profile;
            return preview.Mode is WeaponMode.Indirect or WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles ||
                preview.Mode == WeaponMode.Direct && (profile.HasRatedAbility("IF") || profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM"))
                ? preview.WithNarcBonus() : preview;
        }

        public int ArtilleryRemaining(UnitState unit, int index)
        {
            if (!CanUseSupplemental(unit) || Mission?.AllowsWeapons(unit) == false || unit.HullDown && unit.Definition.Profile.IsVehicle ||
                (uint)index >= unit.Definition.Artillery.Count) return 0;
            var key = (unit, index);
            var profile = unit.Definition.Artillery[index];
            return profile.Shots - artilleryUsed.GetValueOrDefault(key);
        }

        public bool HasSupportAction(UnitState unit)
        {
            if (!CanUseSupplemental(unit) || unit.HullDown && unit.Definition.Profile.IsVehicle) return false;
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
            bool homing = false, ArtilleryAmmo ammunition = ArtilleryAmmo.Standard) =>
            PrepareArtillery(unit, index, point, target, homing, ammunition);

        private ArtilleryPreview PrepareArtillery(UnitState unit, int index, Hex point, UnitState target,
            bool homing, ArtilleryAmmo ammunition, Action<string> trace = null)
        {
            var map = roster.Map;
            if (ArtilleryRemaining(unit, index) <= 0 || !map.Contains(point))
                return new ArtilleryPreview("No available artillery at this point.");
            if (!CanUseArtilleryAmmunition(unit, index, ammunition) || homing && ammunition != ArtilleryAmmo.Standard)
                return new ArtilleryPreview("This artillery ammunition is unavailable.");
            if (ammunition == ArtilleryAmmo.Illumination && (Environment is not { Enabled: true } || target != null))
                return new ArtilleryPreview("Aim illumination at a hex with environmental rules enabled.");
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
                bool underwater = !unit.OnBridgeDeck && !unit.Airborne &&
                    unit.WaterDepthOn(map[unit.Position]) >= shooter.Height;
                if (underwater) return new ArtilleryPreview("Artillery cannot fire underwater.");
                var observer = !homing ? FindOffBoardSpotter(unit, point, firing: true) : null;
                var key = (unit, index);
                bool ranged = rangedIn.TryGetValue(key, out var prior) && prior.Point.Equals(point);
                int numberAtLaunch = homing ? 4 : OffBoardNumber(unit, observer, unit.Airborne) -
                    (ranged && observer != null ? prior.Count : 0);
                if (trace != null)
                    trace(homing ? "Homing: fixed TN 4 on a TAG-designated target." :
                        OffBoardAudit(unit, observer, unit.Airborne) +
                        (prior.Locked && ranged ? " Ranged in: no attack roll on impact." :
                            $" Prior adjustment −{(ranged && observer != null ? prior.Count : 0)} → launch preview TN {numberAtLaunch}."));
                return new ArtilleryPreview(null, point, profile, ranged && prior.Locked && !homing ? 2 : numberAtLaunch,
                    distance, observer, inner, outer, flight, homing, ammunition);
            }
            if (shooter.HasFacing && !unit.HasSpa(PilotAbility.NaturalGrace) && !CombatGeometry.InArc(unit.Position, unit.Facing, point))
                return new ArtilleryPreview("Point lies outside the weapon range or firing arc.");
            if (target != null && (!roster.Owns(target) || target.Team == unit.Team || !target.Position.Equals(point)))
                return new ArtilleryPreview("Select a legal target.");
            if (target?.IsInteriorInfantry == true)
                return new ArtilleryPreview("Aim artillery at the building rather than its infantry occupants.");
            var sight = CombatGeometry.Trace(map, unit.Position, point, attackerProfile: shooter, targetProfile: target?.Definition.Profile,
                attackerAltitude: CombatGeometry.SightAltitude(map, unit), targetAltitude: CombatGeometry.SightAltitude(map, target),
                targetPoint: target == null, attackerHullDown: unit.HullDown, targetHullDown: target?.HullDown == true);
            if (sight.Underwater) return new ArtilleryPreview("Artillery cannot fire underwater.");
            UnitState spotter = null;
            int indirect = 0;
            if (sight.BlockedBy != null || unit.Airborne)
            {
                if (target != null) return new ArtilleryPreview("Indirect artillery must target a point.");
                int best = int.MaxValue;
                foreach (var other in roster.Units)
                {
                    if (other == unit || other.Team != unit.Team || !other.CanAttack || other.Routed || other.DiggingIn || other.HullDown || other.Movement == MovementMode.Sprint ||
                        other.Position.Distance(point) > 21 || !CanSpot(other, point)) continue;
                    var view = CombatGeometry.Trace(map, other.Position, point, attackerProfile: other.Definition.Profile,
                        attackerAltitude: CombatGeometry.SightAltitude(map, other), targetPoint: true, attackerHullDown: other.HullDown);
                    if (view.BlockedBy != null) continue;
                    int value = IndirectArtilleryModifier(other, point) + view.VegetationModifier;
                    if (value >= best) continue;
                    best = value;
                    sight = view;
                    spotter = other;
                }
                if (spotter == null) return new ArtilleryPreview("Indirect artillery needs a friendly spotter.");
                indirect = IndirectArtilleryModifier(spotter, point);
            }
            int bracket = (int)CombatGeometry.RangeOf(distance) * 2;
            int number = shooter.Skill + (unit.Berserk ? -1 : 0) + unit.WeaponAttackPenalty + shooter.FireControlPenalty +
                CombatGeometry.AttackerMovementModifier(unit) + (profile.IsCannon ? bracket : Math.Max(4, bracket)) + 1 +
                (unit.Airborne ? 1 : 0) + (shooter.HasAbility("SHLD") ? 1 : 0) + indirect +
                sight.VegetationModifier + (sight.Cover ? 1 : 0) + (target == null ? 0 : CombatGeometry.TargetModifier(target)) -
                (spotter != null && unit.HasSpa(PilotAbility.ObliqueArtilleryman) ? 1 : 0);
            var environment = Environment?.AttackModifiers(map, unit, unit.Position, point, weapon: true) ?? default;
            number += sight.Smoke + environment.Total;
            if (trace != null)
            {
                var terms = new List<string> { $"base skill {shooter.Skill}" };
                AttackAudit.Add(terms, "Berserkers", unit.Berserk ? -1 : 0);
                AttackAudit.Add(terms, "attacker heat", (int)unit.Readout.Heat);
                AttackAudit.Add(terms, "fire control criticals", unit.Readout.Received(CriticalKind.FireControl) * 2);
                AttackAudit.Add(terms, "fire control equipment", shooter.FireControlPenalty);
                AttackAudit.Add(terms, "magnetic pulse", unit.MagneticPulseActive ? 1 : 0);
                AttackAudit.Add(terms, "attacker movement", CombatGeometry.AttackerMovementModifier(unit));
                AttackAudit.Add(terms, "artillery range", profile.IsCannon ? bracket : Math.Max(4, bracket));
                AttackAudit.Add(terms, "artillery fire", 1);
                AttackAudit.Add(terms, "airborne shooter", unit.Airborne ? 1 : 0);
                AttackAudit.Add(terms, "SHLD", shooter.HasAbility("SHLD") ? 1 : 0);
                AttackAudit.Add(terms, "woods", sight.VegetationModifier);
                AttackAudit.Add(terms, "cover", sight.Cover ? 1 : 0);
                if (target != null) CombatGeometry.ReadTargetFactors(target).Append(terms);
                if (spotter != null) terms.Add(IndirectArtilleryAudit(spotter, point));
                AttackAudit.Add(terms, "Oblique Artilleryman SPA", spotter != null && unit.HasSpa(PilotAbility.ObliqueArtilleryman) ? -1 : 0);
                environment.Append(terms, sight.Smoke);
                trace($"Artillery TN: {string.Join(", ", terms)} = {number}.");
            }
            return new ArtilleryPreview(null, point, profile, number, distance, spotter, inner, outer,
                ammunition: ammunition, directTargetLevel: target?.LevelOn(map[point]));
        }

        private readonly Dictionary<UnitState, Hex> artillerySpots = new();

        private bool CanSpot(UnitState unit, Hex point)
        {
            if (unit.Routed || unit.DiggingIn) return false;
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

        private string IndirectArtilleryAudit(UnitState spotter, Hex point)
        {
            bool? tag = designations.TryGetValue(spotter, out var paint) && paint.Target.Position.Equals(point) ? paint.Hit : null;
            int movement = tag == true ? 0 : CombatGeometry.AttackerMovementModifier(spotter);
            int total = IndirectArtilleryModifier(spotter, point);
            return $"indirect {total:+0;-0} (base +1, {BattleDamage.Name(spotter)} movement {movement:+0;-0;0}, " +
                $"fire or failed TAG {total - 1 - movement:+0;-0;0}, TAG {tag?.ToString() ?? "unused"})";
        }

        private UnitState FindOffBoardSpotter(UnitState shooter, Hex point, bool firing)
        {
            UnitState best = null;
            int bestModifier = 0;
            foreach (var unit in roster.Units)
            {
                if (unit == shooter || unit.Team != shooter.Team || !unit.CanAttack || unit.Routed || unit.Movement == MovementMode.Sprint ||
                    (firing && (!CanSpot(unit, point) || !unit.HasSpa(PilotAbility.ForwardObserver) && artillery.Exists(order =>
                        order.Fired == Number && order.Shot.OffBoard && order.Shot.Spotter == unit)))) continue;
                var sight = CombatGeometry.Trace(roster.Map, unit.Position, point, attackerProfile: unit.Definition.Profile,
                    attackerAltitude: CombatGeometry.SightAltitude(roster.Map, unit), targetPoint: true, attackerHullDown: unit.HullDown);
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

        private string OffBoardAudit(UnitState shooter, UnitState spotter, bool airborne)
        {
            int sensor = spotter == null ? 0 : ElectronicRules.ProbeRadius(spotter) > 0 ? -2 : spotter.Definition.Profile.HasAbility("RCN") ? -1 : 0;
            int spotting = spotter == null ? 0 : -1, spotterTn = OffBoardSpotterModifier(spotter);
            return $"Off-board TN: base skill {shooter.Definition.Profile.Skill} + 7, observer {spotting:+0;-0;0}, " +
                $"probe/RCN {sensor:+0;-0;0}, observer also firing {spotterTn - spotting - sensor:+0;-0;0}, airborne {(airborne ? 1 : 0):+0;0}, " +
                $"magnetic pulse {(shooter.MagneticPulseActive ? 1 : 0):+0;0}, Oblique Artilleryman {(shooter.HasSpa(PilotAbility.ObliqueArtilleryman) ? -1 : 0):+0;-0;0} " +
                $"= {OffBoardNumber(shooter, spotter, airborne)}.";
        }

        public bool DeclareArtillery(UnitState unit, int index, Hex point, UnitState target = null,
            bool homing = false, ArtilleryAmmo ammunition = ArtilleryAmmo.Standard)
        {
            string calculation = null;
            var preview = PrepareArtillery(unit, index, point, target, homing, ammunition, value => calculation = value);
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
                AirborneLaunch = unit.Airborne, DirectTarget = target,
                PriorShots = priorShots, SpotterModifier = preview.OffBoard ? OffBoardSpotterModifier(preview.Spotter) :
                    preview.Spotter == null ? 0 : IndirectArtilleryModifier(preview.Spotter, point) });
            ArtilleryLaunched?.Invoke(unit, point, preview.Profile.SupportsHoming || preview.Profile.Code.StartsWith("ART-CM", StringComparison.Ordinal));
            if (preview.Spotter != null) artillerySpots[preview.Spotter] = point;
            Log($"{ArtilleryName(preview)} at {point.ToOffset()}, " +
                $"impact turn {Number + preview.FlightTurns} (TN {preview.Number}) — {BattleDamage.Name(unit)}.",
                detail: $"{calculation}\nArtillery rating: {preview.Profile.Damage}/{preview.Profile.OuterDamage} printed → " +
                    $"{preview.Inner}/{preview.Outer} effective (inner/outer); {preview.Ammunition} ammunition.");
            return true;
        }

        public bool CanGuideHoming(UnitState unit) => combatWork == null && unit != null && roster.Owns(unit) && !unit.IsDestroyed && unit.Carrier == null &&
            Phase == TurnPhase.Combat && ActiveTeam == unit.Team &&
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
            target != null && roster.Owns(target) && !target.IsDestroyed && target.Carrier == null && target.Team != order.Attacker.Team &&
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

        internal bool HasAiHomingAim(Team side, UnitState target) => artillery.Exists(order =>
            order.Attacker.Team == side && order.Shot.Homing && order.Arrival == Number && order.GuidedTarget == null &&
            (!order.AirborneLaunch || !target.Airborne) && order.Shot.Point.Distance(target.Position) <= 21);

        internal bool HasAiArtilleryLaunch(UnitState unit, int weapon) =>
            artillery.Exists(order => order.Attacker == unit && order.Weapon == weapon && order.Fired == Number);

        internal double ForecastHomingDamage(Team team, UnitState target, bool alreadyGuided)
        {
            double expected = 0;
            foreach (var order in artillery)
            {
                if (order.Attacker.Team != team || !order.Shot.Homing || order.Arrival != Number) continue;
                if (alreadyGuided ? order.GuidedTarget != target : order.GuidedTarget != null || !EligiblePaint(order, target)) continue;
                expected += order.Shot.Inner.Points * order.Shot.HitChance;
                if (!alreadyGuided) break; // GuideHoming assigns the first eligible order.
            }
            return expected;
        }

        private void ResolveArtillery(Team side)
        {
            foreach (var entry in artillery)
            {
                if (entry.Attacker.Team != side) continue;
                var shot = entry.Shot;
                var key = (entry.Attacker, entry.Weapon);
                if (entry.Fired == Number && shot.OffBoard && !shot.Homing)
                {
                    entry.Shot = shot.WithNumber(OffBoardNumber(entry.Attacker, shot.Spotter, entry.AirborneLaunch));
                    Log(null, detail: OffBoardAudit(entry.Attacker, shot.Spotter, entry.AirborneLaunch));
                }
                if (entry.Arrival != Number) continue;
                if (entry.Defense >= 2 || entry.Defense == 1 && !shot.Inner.Present)
                {
                    Log($"{ArtilleryName(shot)} intercepted by point defense on turn {Number}.",
                        detail: "Point defense removed the round before any attack or scatter dice.");
                    continue;
                }
                if (entry.Defense == 1) shot = shot.WithMissileDefense();
                if (shot.Homing)
                {
                    var target = entry.GuidedTarget ?? roster.Units.FirstOrDefault(candidate => EligiblePaint(entry, candidate));
                    if (target == null)
                    {
                        Log($"{ArtilleryName(shot)} arrives on turn {Number} without a TAG designation.");
                        continue;
                    }
                    int homingFirst = CombatD6(), homingSecond = CombatD6();
                    bool homingHit = homingFirst + homingSecond >= shot.Number;
                    Log($"{ArtilleryName(shot)} arrives on turn {Number}: {homingFirst}+{homingSecond} vs TN {shot.Number}, " +
                        (homingHit ? $"hit {BattleDamage.Name(target)}." : "missed without scatter."),
                        detail: entry.Defense == 1 ? $"PNT: +1 TN and half damage, rounded down to {shot.Inner}." : null);
                    if (homingHit)
                    {
                        ArtilleryImpact?.Invoke(target.Position, 0);
                        RecordHomingDamage(target, shot.Inner.Points, homingFirst == 6 && homingSecond == 6);
                    }
                    continue;
                }
                bool locked = shot.OffBoard && rangedIn.TryGetValue(key, out var prior) && prior.Point.Equals(shot.Point) && prior.Locked;
                int initialNumber = shot.Number;
                string correction = entry.Defense == 1 ? $"PNT: +1 TN and half damage, rounded down to {shot.Inner}. " : "";
                if (shot.OffBoard && entry.PriorShots > 0 && FindOffBoardSpotter(entry.Attacker, shot.Point, firing: false) != null)
                {
                    shot = shot.WithNumber(shot.Number - entry.PriorShots);
                    correction = $"Prior shots −{entry.PriorShots}. ";
                }
                else if (!shot.OffBoard && shot.Spotter != null)
                {
                    shot = shot.WithNumber(shot.Number - entry.SpotterModifier + IndirectArtilleryModifier(shot.Spotter, shot.Point));
                    correction = $"Replaced launch spotter modifier {entry.SpotterModifier} with {IndirectArtilleryAudit(shot.Spotter, shot.Point)}. ";
                }
                int first = locked ? 0 : CombatD6(), second = locked ? 0 : CombatD6();
                bool hit = locked || first + second >= shot.Number;
                if (hit && shot.OffBoard && rangedIn.TryGetValue(key, out var previous) && previous.Point.Equals(shot.Point))
                    rangedIn[key] = (previous.Point, previous.Count, true);
                int? scatterDie = hit ? null : CombatD6();
                Hex impact = scatterDie.HasValue ? shot.Scatter(first + second, (HexDirection)(scatterDie.Value - 1)) : shot.Point;
                Log($"{ArtilleryName(shot)} impact turn {Number}: " + (locked ? "ranged in" : $"{first}+{second} vs TN {shot.Number}") +
                    $", {(hit ? "hit" : "scatter")} at {impact.ToOffset()}.",
                    detail: $"{correction}TN {initialNumber} → {shot.Number}." +
                        (scatterDie.HasValue ? $" Roll {first + second}, miss margin {shot.Number - first - second}, direction die {scatterDie.Value}: " +
                            $"{shot.Point.ToOffset()} → {impact.ToOffset()} ({shot.Point.Distance(impact)} hexes)." :
                            locked ? " Ranged-in automatic hit; no dice consumed." : $" {first}+{second} = {first + second}, hit."));
                if (!roster.Map.Contains(impact)) continue;
                int impactLevel = (hit ? shot.DirectTargetLevel : null) ?? VtolRoutes.Surface(roster.Map[impact]);
                ArtilleryImpact?.Invoke(impact, shot.Radius);
                if (shot.Ammunition == ArtilleryAmmo.Illumination)
                {
                    roster.Map.Illuminate(impact, shot.Radius, Number + 9);
                    Log($"Illumination at {impact.ToOffset()} through End of turn {Number + 9}.",
                        detail: $"{shot.Radius}-hex illumination radius. No unit or structural damage.");
                    continue;
                }
                if (shot.Ammunition != ArtilleryAmmo.Standard)
                {
                    EnvironmentalBlast(impact, shot.Radius, shot.Inner.Points, shot.Outer.Points);
                    foreach (var target in roster.Units)
                    {
                        if (target.Carrier != null || target.IsDestroyed || target.Definition.Profile == null ||
                            shot.Ammunition == ArtilleryAmmo.Flechette && target.Definition.Profile.Kind != UnitKind.ConventionalInfantry)
                            continue;
                        var rating = shot.DamageAt(ArtilleryBlastRing(impact, impactLevel, target, shot.Radius));
                        int points = ResolveArtilleryDamage(rating, $"{ArtilleryName(shot)} at {BattleDamage.Name(target)}", rating.Points);
                        RecordMoraleArtillery(entry, target, ApplyAreaShelter(target, points), hit && first == 6 && second == 6);
                    }
                    if (shot.Ammunition != ArtilleryAmmo.Flechette)
                        DamageBuildingsInBlast(impact, shot.Radius, distance =>
                            ResolveArtilleryDamage(shot.DamageAt(distance), "Structural artillery damage"), ArtilleryName(shot));
                    continue;
                }
                int inner = ResolveArtilleryDamage(shot.Inner, "Artillery inner ring");
                int outer = ResolveArtilleryDamage(shot.Outer, "Artillery outer ring");
                EnvironmentalBlast(impact, shot.Radius, inner, outer);
                foreach (var target in roster.Units)
                {
                    if (target.Carrier != null || target.IsDestroyed || target.Definition.Profile == null) continue;
                    int distance = ArtilleryBlastRing(impact, impactLevel, target, shot.Radius);
                    if (distance > shot.Profile.Radius) continue;
                    RecordMoraleArtillery(entry, target, ApplyAreaShelter(target, distance < 2 ? inner : outer), hit && first == 6 && second == 6);
                }
                DamageBuildingsInBlast(impact, shot.Radius, distance => distance < 2 ? inner : outer, ArtilleryName(shot));
            }
            artillery.RemoveAll(entry => entry.Attacker.Team == side && entry.Arrival == Number);
        }

        private void RecordMoraleArtillery(ArtilleryOrder order, UnitState target, int points, bool natural)
        {
            int before = Health(target);
            damage.RecordArtillery(target, points, natural);
            NoteMorale(target, before - Health(target), false, order.Attacker,
                cruise: order.Shot.Profile.Code.StartsWith("ART-CM", StringComparison.Ordinal));
        }

        private int ResolveArtilleryDamage(DamagePotential rating, string source, int onFailedMinimal = 0)
        {
            if (!rating.Minimal) return rating.Points;
            int die = CombatD6(), points = die >= 4 ? 1 : onFailedMinimal;
            Log(null, detail: $"{source}: minimal damage d6 {die} vs 4 → {points} damage.");
            return points;
        }

        private int SpottingPenalty(UnitState unit) =>
            edgeObservers?.Contains(unit) != true && (spotted.ContainsKey(unit) || artillerySpots.ContainsKey(unit)) &&
                !(designations.TryGetValue(unit, out var tag) && tag.Hit) ? 1 : 0;

        private void ResetSpecialActions()
        {
            designations.Clear();
            narcUsed.Clear();
            artilleryUsed.Clear();
            artillerySpots.Clear();
            edgeObservers?.Clear();
            movementEdge?.Clear();
            declinedSupport.Clear();
            switchedEcm.Clear();
        }
    }
}
