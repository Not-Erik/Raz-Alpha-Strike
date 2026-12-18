using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BattleConclusion { Ongoing, AlliedVictory, EnemyVictory, Draw }

    internal sealed class BattleDamage
    {
        private enum Effect { None, Ammo, Engine, FireControl, Movement, Weapon, CrewStunned, CrewKilled, MotiveLoss, MotiveHalf, MotiveStop, Destroy }
        private readonly List<(UnitState Unit, Effect Effect)> pending = new();
        private readonly Func<int> die;
        private readonly Action<string> log;

        internal BattleDamage(Func<int> die, Action<string> log) { this.die = die; this.log = log; }

        internal void Record(AttackResult result, Func<int> combatDie)
        {
            int targetDepth = result.Declaration.Physical?.TargetWaterDepth ??
                (result.Declaration.Weapon.PartiallySubmerged ? 1 : result.Declaration.Weapon.SubmergedTarget ? 2 : 0);
            var target = result.Declaration.Target;
            int remaining = result.TargetDamage;
            var checks = result.Checks;
            var rider = target?.ExternalPassenger;
            if (rider != null && !rider.Lethal && result.Hits > 0)
            {
                int redirect = combatDie();
                log($"{Name(target)} mechanized passenger check: {redirect}.");
                if (redirect >= 5 && remaining > 0)
                {
                    int absorbed = Math.Min(remaining, rider.Readout.Armor + rider.Readout.Structure);
                    Allocate(rider, absorbed, CriticalTrigger.None);
                    remaining -= absorbed;
                    if (remaining == 0) checks &= result.TargetHeat > 0 ? CriticalTrigger.AntiMech : CriticalTrigger.None;
                }
            }
            Allocate(target, remaining, checks, targetDepth, !result.Declaration.Physical.HasValue &&
                result.Declaration.Weapon.Defense.PiercingEnergy);
            if ((checks & CriticalTrigger.Ammunition) != 0 && target is { Lethal: false })
            {
                bool first = true;
                foreach (var gate in result.AmmunitionChecks)
                {
                    if (gate.First + gate.Second < 10) continue;
                    if (first) first = false;
                    else QueueCritical(target, CriticalTrigger.Ammunition.ToString(), reengineered: false);
                }
            }
            Allocate(result.Declaration.Attacker, result.SelfDamage, result.SelfChecks,
                result.Declaration.Physical?.AttackerWaterDepth ?? 0);
        }

        internal void RecordArtillery(UnitState target, int points, bool natural, bool area = true, Func<int> combatDie = null)
            => RecordAreaAttack(target, points, natural, area, combatDie, artillery: true);

        internal void RecordBsp(UnitState target, int points, bool natural, bool area, Func<int> combatDie)
            => RecordAreaAttack(target, points, natural, area, combatDie, artillery: false);

        internal void RecordMine(UnitState target, int points) =>
            Allocate(target, points, target.Definition.Profile?.HasAbility("BAR") == true ? CriticalTrigger.BarrierArmor : CriticalTrigger.None);

        internal void RecordHazard(UnitState target, int points, int depth = 0)
        {
            if (target.Definition.Profile == null || target.Lethal) return;
            var checks = AttackResolution.DamageChecks(target, points, depth, false, die, out var hull);
            if (hull is { } save) log($"{Name(target)} hazard hull save: {save.First}+{save.Second}.");
            Allocate(target, points, checks, depth);
        }

        private void RecordAreaAttack(UnitState target, int points, bool natural, bool area, Func<int> combatDie, bool artillery)
        {
            if (points <= 0) return;
            int incoming = points;
            if (artillery) points = ArtilleryDamage(target, incoming);
            var trigger = natural ? CriticalTrigger.NaturalTwelve : CriticalTrigger.None;
            if (target.Definition.Profile.HasAbility("BAR")) trigger |= CriticalTrigger.BarrierArmor;
            if (target.ExternalPassenger is { } rider)
            {
                if (area) Allocate(rider, artillery ? ArtilleryDamage(rider, incoming) : incoming, CriticalTrigger.None);
                else if (!rider.Lethal && combatDie != null)
                {
                    int redirect = combatDie();
                    log($"{Name(target)} mechanized passenger check: {redirect}.");
                    if (redirect >= 5)
                    {
                        int redirected = Math.Min(points, rider.Readout.Armor + rider.Readout.Structure);
                        Allocate(rider, redirected, CriticalTrigger.None);
                        points -= redirected;
                        if (points == 0) trigger = CriticalTrigger.None;
                    }
                }
            }
            Allocate(target, points, trigger);
        }

        private static int ArtilleryDamage(UnitState target, int damage)
        {
            if (target.HasArmorAbility("RCA")) damage = (damage + 1) / 2;
            if (target.HasArmorAbility("RFA")) damage *= 2;
            return damage;
        }

        private void Allocate(UnitState unit, int damage, CriticalTrigger checks, int depth = 0, bool reengineered = false)
        {
            if (unit?.Definition.Profile == null || unit.IsDestroyed || unit.Lethal) return;
            var before = unit.Readout;
            int armor = Math.Min(before.Armor, damage);
            int structure = Math.Min(before.Structure, damage - armor);
            if (damage > 0)
            {
                unit.UpdateReadout(before.Armor - armor, before.Structure - structure);
                log($"{Name(unit)} takes {damage}: {armor} armor, {structure} structure.");
            }
            if (unit.Definition.Profile.IsInfantry) checks = CriticalTrigger.None;
            else if (structure > 0 && !unit.Lethal) checks |= CriticalTrigger.Structure;
            foreach (var trigger in new[] { CriticalTrigger.NaturalTwelve, CriticalTrigger.Structure,
                CriticalTrigger.BarrierArmor, CriticalTrigger.HullBreach, CriticalTrigger.DeathFromAbove, CriticalTrigger.AntiMech,
                CriticalTrigger.Ammunition, CriticalTrigger.AimedFire, CriticalTrigger.HumanTro, CriticalTrigger.Swordsman })
                if ((checks & trigger) != 0) QueueCritical(unit, trigger.ToString(), reengineered);
            if (damage > 0 && !unit.Lethal && unit.Definition.Profile.IsVehicle) QueueMotive(unit);
            if (unit.Lethal || (depth >= 2 && damage > 0 && unit.Readout.Armor == 0))
                pending.Add((unit, Effect.Destroy));
        }

        private void QueueCritical(UnitState unit, string trigger, bool reengineered)
        {
            if (!unit.ArmoredComponentsSpent && unit.Definition.Profile.HasAbility("ARM"))
            {
                unit.ArmoredComponentsSpent = true;
                log($"{Name(unit)} ARM absorbs the {trigger} critical check.");
                return;
            }
            pending.Add((unit, Roll(unit, trigger, reengineered)));
            if (unit.Definition.Profile.Kind == UnitKind.IndustrialMech) pending.Add((unit, Roll(unit, trigger, reengineered)));
        }

        private void QueueMotive(UnitState unit)
        {
            var profile = unit.Definition.Profile;
            int modifier = (profile.IsVtol ? 2 : profile.Motive is GroundMotive.Wheeled or GroundMotive.Hover ? 1 : 0) -
                (profile.HasAbility("ARS") ? 1 : 0);
            int first = die(), second = die();
            var effect = (first + second + modifier) switch
            {
                >= 12 => Effect.MotiveStop,
                11 => Effect.MotiveHalf,
                9 or 10 => Effect.MotiveLoss,
                _ => Effect.None
            };
            log($"{Name(unit)} motive check: {first}+{second} ({modifier:+0;-0;0}) → {effect}.");
            pending.Add((unit, effect));
        }

        private Effect Roll(UnitState unit, string trigger, bool reengineered = false)
        {
            int first = die(), second = die();
            int modifier = (unit.HasArmorAbility("IRA") ? 1 : 0) -
                (unit.Definition.Profile.HasAbility("CR") ? reengineered ? 1 : 2 : 0);
            int total = first + second + modifier;
            var effect = unit.Definition.Profile.IsVehicle ? total switch
            {
                2 => Effect.Ammo, 3 => Effect.CrewStunned, 4 or 5 => Effect.FireControl,
                9 or 10 => Effect.Weapon, 11 => Effect.CrewKilled, 12 => Effect.Engine, _ => Effect.None
            } : total switch
            {
                2 => Effect.Ammo, 3 or 11 => Effect.Engine, 4 or 10 => Effect.FireControl,
                6 or 8 => Effect.Weapon, 7 => Effect.Movement, 12 => Effect.Destroy, _ => Effect.None
            };
            if (total > 12) effect = Effect.Engine;
            log($"{Name(unit)} critical ({trigger}, {modifier:+0;-0;0}): {first}+{second} → {effect}.");
            return effect;
        }

        internal void Apply(UnitRoster roster, Action<UnitState> removed, Action<UnitState> crashed, Action<UnitState> passengerChanged)
        {
            RestoreHarJel(roster);
            foreach (var entry in pending)
            {
                var unit = entry.Unit;
                if (!unit.IsDestroyed && !unit.Lethal && entry.Effect is Effect.MotiveLoss or Effect.MotiveHalf or Effect.MotiveStop)
                {
                    bool wasMobile = unit.PermanentGroundMove > 0;
                    unit.ApplyMotiveHit(entry.Effect == Effect.MotiveStop ? 12 : entry.Effect == Effect.MotiveHalf ? 11 : 9);
                    if (wasMobile && unit.PermanentGroundMove == 0)
                    {
                        if (unit.Airborne)
                        {
                            Crash(unit);
                            crashed(unit);
                        }
                        else if (GroundMovement.WaterDepth(roster.Map[unit.Position], unit.Definition.Profile) >= unit.Definition.Profile.Height)
                            ExtraDamage(unit, "motive system sinking", true);
                    }
                }
                else ApplyEffect(unit, entry.Effect);
            }
            pending.Clear();
            var destroyed = new List<UnitState>();
            foreach (var unit in roster.AllUnits)
                if (unit.IsDestroyed) destroyed.Add(unit);
            foreach (var unit in destroyed) Remove(roster, unit, removed, passengerChanged);
            foreach (var unit in roster.AllUnits) unit.ArmorAbilitiesActive = unit.Readout.Armor > 0;
        }

        private void RestoreHarJel(UnitRoster roster)
        {
            foreach (var unit in roster.AllUnits)
            {
                var profile = unit.Definition.Profile;
                int armor = unit.Readout.Armor;
                int repair = profile?.HasAbility("BHJ3") == true ? 2 : profile?.HasAbility("BHJ2") == true ? 1 : 0;
                if (armor > 0 && repair > 0 && armor < unit.MaxArmor)
                {
                    unit.UpdateReadout(Math.Min(unit.MaxArmor, armor + repair), unit.Readout.Structure);
                    log($"{Name(unit)} HarJel restores {unit.Readout.Armor - armor} armor.");
                }
            }
        }

        internal void Crash(UnitState unit)
        {
            unit.Crash();
            log($"{Name(unit)} crashes and is immobilized.");
            ExtraDamage(unit, "VTOL crash", true, barrierCheck: unit.Definition.Profile.HasAbility("BAR"));
        }

        internal void Remove(UnitRoster roster, UnitState unit, Action<UnitState> removed, Action<UnitState> passengerChanged)
        {
            if (!roster.RemoveDestroyed(unit)) return;
            foreach (var passenger in new List<UnitState>(unit.Passengers))
            {
                if (!passenger.IsDestroyed && !passenger.Lethal && passenger.Bay == TransportBay.External &&
                    TransportRules.EmergencyExit(roster, unit, passenger) is { } destination)
                {
                    roster.Disembark(passenger, destination, unit.Airborne);
                    log($"{Name(passenger)} evacuates the destroyed carrier.");
                    passengerChanged(passenger);
                    continue;
                }
                passenger.Destroy();
                Remove(roster, passenger, removed, passengerChanged);
            }
            log($"{Name(unit)} destroyed.");
            removed(unit);
        }

        private void ApplyEffect(UnitState unit, Effect effect)
        {
            if (unit.IsDestroyed || effect == Effect.None) return;
            if (effect is Effect.Destroy or Effect.CrewKilled || (effect == Effect.Engine && unit.Readout.Received(CriticalKind.Engine) >= 1))
            {
                if (effect == Effect.Engine)
                    unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, critical: CriticalKind.Engine);
                unit.Destroy();
                return;
            }
            if (unit.Lethal) return;
            if (effect == Effect.CrewStunned)
            {
                unit.StunCrew();
                log($"{Name(unit)} crew will be stunned next turn.");
                return;
            }
            if (effect == Effect.Ammo)
            {
                var profile = unit.Definition.Profile;
                if (CombatGeometry.HasAbility(profile, "ENE") || CombatGeometry.HasAbility(profile, "CASEII"))
                    log($"{Name(unit)} ignores the ammo hit.");
                else if (CombatGeometry.HasAbility(profile, "CASE")) ExtraDamage(unit, "CASE", true);
                else unit.Destroy();
                return;
            }
            if ((effect == Effect.Weapon && !HasWeapon(unit)) ||
                (effect == Effect.Movement && unit.PermanentGroundMove == 0 && unit.JumpMove == 0 && unit.JumpTmm == 0))
            {
                ExtraDamage(unit, "inapplicable critical", false);
                return;
            }
            var kind = effect switch
            {
                Effect.Engine => CriticalKind.Engine, Effect.FireControl => CriticalKind.FireControl,
                Effect.Movement => CriticalKind.Movement, _ => CriticalKind.Weapon
            };
            unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, critical: kind);
            log($"{Name(unit)} suffers {kind} critical.");
        }

        private static bool HasWeapon(UnitState unit)
        {
            foreach (var range in new[] { WeaponRange.Short, WeaponRange.Medium, WeaponRange.Long })
            {
                var damage = unit.WeaponDamage(range);
                if (damage.Points > 0 || damage.Minimal) return true;
            }
            return false;
        }

        private void ExtraDamage(UnitState unit, string source, bool checkStructure, bool barrierCheck = false)
        {
            var hp = unit.Readout;
            log($"{Name(unit)} takes one extra damage ({source}).");
            if (hp.Armor > 0)
            {
                unit.UpdateReadout(hp.Armor - 1, hp.Structure);
                if (barrierCheck) ApplyEffect(unit, Roll(unit, "crash BAR"));
            }
            else if (hp.Structure <= 1) unit.Destroy();
            else
            {
                unit.UpdateReadout(0, hp.Structure - 1);
                if (checkStructure)
                {
                    var first = Roll(unit, $"{source} structure");
                    var second = unit.Definition.Profile.Kind == UnitKind.IndustrialMech ?
                        Roll(unit, $"{source} structure") : Effect.None;
                    ApplyEffect(unit, first);
                    ApplyEffect(unit, second);
                    if (barrierCheck && !unit.IsDestroyed)
                        ApplyEffect(unit, Roll(unit, "crash BAR"));
                }
            }
        }

        internal static string Name(UnitState unit) => $"{unit.Team} {unit.Definition.DisplayName} ({unit.Position.ToOffset()})";
    }
}
