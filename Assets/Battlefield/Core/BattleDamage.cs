using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BattleConclusion { Ongoing, AlliedVictory, EnemyVictory, Draw }

    internal sealed class BattleDamage
    {
        private enum Effect { None, Ammo, Engine, FireControl, Movement, Weapon, CrewStunned, CrewKilled, MotiveLoss, MotiveHalf, MotiveStop, Destroy }
        private static readonly string[] RatedWeapons = { "AC", "FLK", "HT", "IF", "LRM", "REAR", "SRM", "TOR", "TUR" };
        private readonly List<(UnitState Unit, Effect Effect)> pending = new();
        internal event Action<UnitState, int, int> Allocated;
        internal bool HasPending => pending.Count != 0;
        private Func<int> die;
        private Action<string, string> writeLog;

        private readonly Queue<(int Index, string Trigger, bool Rel, string Summary)> criticalReviews = new();
        [CheckpointOptional] private Dictionary<int, (bool Motive, int Natural)> reviewDice;
        internal bool ReviewCombatCriticals { get; set; }
        internal bool ReviewMotive => reviewDice?.GetValueOrDefault(criticalReviews.Peek().Index).Motive == true;
        internal int ReviewNaturalRoll => reviewDice?.GetValueOrDefault(criticalReviews.Peek().Index).Natural ?? 0;

        internal bool TryCriticalReview(out UnitState unit, out string summary)
        {
            unit = null;
            summary = null;
            if (!criticalReviews.TryPeek(out var roll)) return false;
            unit = pending[roll.Index].Unit;
            summary = roll.Summary;
            return true;
        }

        internal void RerollCriticalReview()
        {
            var entry = criticalReviews.Peek();
            var unit = pending[entry.Index].Unit;
            var effect = ReviewMotive ? RollMotive(unit, reroll: true) : Roll(unit, entry.Trigger + " reroll", entry.Rel);
            pending[entry.Index] = (unit, effect);
        }

        internal void AdvanceCriticalReview()
        {
            var entry = criticalReviews.Dequeue();
            reviewDice?.Remove(entry.Index);
        }

        private void ReviewDice(string trigger, bool reengineered, bool motive, int first, int second, Effect effect)
        {
            criticalReviews.Enqueue((pending.Count, trigger, reengineered, $"{first}+{second} → {effect}"));
            (reviewDice ??= new())[pending.Count] = (motive, first + second);
        }

        internal BattleDamage(Func<int> die, Action<string, string> log) { this.die = die; writeLog = log; }

        private void Log(string summary, string detail = null) => writeLog(summary, detail);

        internal void Record(AttackResult result, Func<int> combatDie, int? deliveredDamage = null)
        {
            int targetDepth = result.Declaration.Physical?.TargetWaterDepth ??
                (result.Declaration.Weapon.PartiallySubmerged ? 1 : result.Declaration.Weapon.SubmergedTarget ? 2 : 0);
            var target = result.Declaration.Target;
            int remaining = deliveredDamage ?? result.TargetDamage;
            var checks = result.Checks;
            if (deliveredDamage == 0 && result.TargetDamage > 0 && result.TargetHeat == 0) checks = CriticalTrigger.None;
            var rider = target?.ExternalPassenger;
            if (rider != null && !rider.Lethal && result.Hits > 0)
            {
                int redirect = combatDie();
                Log($"{Name(target)} mechanized passenger check: {redirect}.",
                    $"MEC/XMEC: d6 {redirect} vs 5 → {(redirect >= 5 ? "redirect damage" : "carrier keeps damage")}.");
                if (redirect >= 5 && remaining > 0)
                {
                    int absorbed = Math.Min(remaining, rider.Readout.Armor + rider.Readout.Structure);
                    Allocate(rider, absorbed, CriticalTrigger.None);
                    remaining -= absorbed;
                    Log(null, $"Mechanized damage split: incoming {deliveredDamage ?? result.TargetDamage} − passenger {absorbed} = carrier {remaining}.");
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

        internal void QueueStructuralDestruction(UnitState unit) => pending.Add((unit, Effect.Destroy));

        internal void RecordDepthPressure(UnitState target)
        {
            if (target.Definition.Profile.IsInfantry) RecordHazard(target, 1);
            else QueueCritical(target, "extreme water depth", reengineered: false);
        }

        internal void RecordHazard(UnitState target, int points, int depth = 0, bool checkMotive = true)
        {
            if (target.Definition.Profile == null || target.Lethal) return;
            var checks = AttackResolution.DamageChecks(target, points, depth, false, die, out var hull);
            if (hull is { } save) Log($"{Name(target)} hazard hull save: {save.First}+{save.Second}.");
            Allocate(target, points, checks, depth, checkMotive: checkMotive);
        }

        private void RecordAreaAttack(UnitState target, int points, bool natural, bool area, Func<int> combatDie, bool artillery)
        {
            if (points <= 0) return;
            int incoming = points;
            if (artillery) points = ArtilleryDamage(target, incoming);
            Log(null, $"{(artillery ? "Artillery" : "BSP")} damage to {Name(target)}: {incoming} base → {points} after armor modifiers.");
            var trigger = natural ? CriticalTrigger.NaturalTwelve : CriticalTrigger.None;
            if (target.Definition.Profile.HasAbility("BAR")) trigger |= CriticalTrigger.BarrierArmor;
            if (target.ExternalPassenger is { } rider)
            {
                if (area) Allocate(rider, artillery ? ArtilleryDamage(rider, incoming) : incoming, CriticalTrigger.None);
                else if (!rider.Lethal && combatDie != null)
                {
                    int redirect = combatDie();
                    Log($"{Name(target)} mechanized passenger check: {redirect}.",
                        $"MEC/XMEC: d6 {redirect} vs 5 → {(redirect >= 5 ? "redirect damage" : "carrier keeps damage")}.");
                    if (redirect >= 5)
                    {
                        int redirected = Math.Min(points, rider.Readout.Armor + rider.Readout.Structure);
                        Allocate(rider, redirected, CriticalTrigger.None);
                        points -= redirected;
                        Log(null, $"Mechanized damage split: passenger {redirected}, carrier {points}.");
                        if (points == 0) trigger = CriticalTrigger.None;
                    }
                }
            }
            Allocate(target, points, trigger);
        }

        private int ArtilleryDamage(UnitState target, int damage)
        {
            if (target.HasArmorAbility("RCA"))
            {
                int reduced = (damage + 1) / 2;
                Log(null, $"{Name(target)} RCA artillery damage: {damage} ÷ 2 rounded up → {reduced}.");
                damage = reduced;
            }
            if (target.HasArmorAbility("RFA"))
            {
                Log(null, $"{Name(target)} RFA artillery damage: {damage} × 2 → {damage * 2}.");
                damage *= 2;
            }
            return damage;
        }

        private void Allocate(UnitState unit, int damage, CriticalTrigger checks, int depth = 0, bool reengineered = false, bool checkMotive = true)
        {
            if (unit?.Definition.Profile == null) return;
            if (unit.IsDestroyed || unit.Lethal)
            {
                if (damage > 0) Log(null, $"{Name(unit)} cannot receive {damage} more damage: already has lethal damage.");
                return;
            }
            var before = unit.Readout;
            int armor = Math.Min(before.Armor, damage);
            int structure = Math.Min(before.Structure, damage - armor);
            if (damage > 0)
            {
                unit.UpdateReadout(before.Armor - armor, before.Structure - structure);
                if (armor + structure > 0) Allocated?.Invoke(unit, armor, structure);
                Log($"{Name(unit)} takes {damage}: {armor} armor, {structure} structure.",
                    $"{Name(unit)} allocation: armor {before.Armor} − {armor} = {unit.Readout.Armor}; " +
                    $"structure {before.Structure} − {structure} = {unit.Readout.Structure}; excess {damage - armor - structure}.");
            }
            if (unit.Definition.Profile.IsInfantry) checks = CriticalTrigger.None;
            else if (structure > 0 && !unit.Lethal) checks |= CriticalTrigger.Structure;
            foreach (var trigger in new[] { CriticalTrigger.NaturalTwelve, CriticalTrigger.Structure,
                CriticalTrigger.BarrierArmor, CriticalTrigger.HullBreach, CriticalTrigger.DeathFromAbove, CriticalTrigger.AntiMech,
                CriticalTrigger.Ammunition, CriticalTrigger.AimedFire, CriticalTrigger.HumanTro, CriticalTrigger.Swordsman })
                if ((checks & trigger) != 0) QueueCritical(unit, trigger.ToString(), reengineered);
            if (checkMotive && damage > 0 && !unit.Lethal && unit.Definition.Profile.IsVehicle) QueueMotive(unit);
            if (unit.Lethal || (depth >= 2 && damage > 0 && unit.Readout.Armor == 0))
            {
                pending.Add((unit, Effect.Destroy));
                Log(null, $"{Name(unit)} destruction queued: {(unit.Lethal ? "structure depleted" : "submerged and armor depleted")}.");
            }
        }

        internal void Reconnect(Func<int> roll, Action<string, string> log) => (die, writeLog) = (roll, log);

        private void QueueCritical(UnitState unit, string trigger, bool reengineered)
        {
            if (!unit.ArmoredComponentsSpent && unit.Definition.Profile.HasAbility("ARM"))
            {
                unit.ArmoredComponentsSpent = true;
                Log($"{Name(unit)} ARM absorbs the {trigger} critical check.");
                return;
            }
            pending.Add((unit, Roll(unit, trigger, reengineered)));
            if (unit.Definition.Profile.Kind == UnitKind.IndustrialMech) pending.Add((unit, Roll(unit, trigger, reengineered)));
        }

        private void QueueMotive(UnitState unit) => pending.Add((unit, RollMotive(unit)));

        private Effect RollMotive(UnitState unit, bool reroll = false)
        {
            var profile = unit.Definition.Profile;
            int motive = profile.IsVtol ? 2 : profile.Motive is GroundMotive.Wheeled or GroundMotive.Hover ? 1 : 0;
            int ars = profile.HasAbility("ARS") ? -1 : 0;
            int modifier = motive + ars;
            int first = die(), second = die();
            var effect = (first + second + modifier) switch
            {
                >= 12 => Effect.MotiveStop,
                11 => Effect.MotiveHalf,
                9 or 10 => Effect.MotiveLoss,
                _ => Effect.None
            };
            Log($"{Name(unit)} motive check: {first}+{second} ({modifier:+0;-0;0}) → {effect}.",
                $"Motive total: {first}+{second}, motive type {motive:+0;-0;0}, ARS {ars:+0;-0;0} = {first + second + modifier}. Effect: {effect}.");
            if (!reroll && ReviewCombatCriticals && effect != Effect.None &&
                unit.EnvironmentMap?.CommandBattle?.CanUseCampaignEdge(unit, CampaignEdgeUse.MotiveReroll) == true)
                ReviewDice("Motive damage", false, true, first, second, effect);
            return effect;
        }

        private Effect Roll(UnitState unit, string trigger, bool reengineered = false)
        {
            int first = die(), second = die();
            int ira = unit.HasArmorAbility("IRA") ? 1 : 0;
            int cr = unit.Definition.Profile.HasAbility("CR") ? reengineered ? -1 : -2 : 0;
            int modifier = ira + cr;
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
            if (effect == Effect.None && !trigger.EndsWith(" reroll", StringComparison.Ordinal) &&
                unit.EnvironmentMap?.CommandBattle?.UseCampaignCriticalReroll(unit) == true)
                return Roll(unit, trigger + " reroll", reengineered);
            if (ReviewCombatCriticals && effect != Effect.None && (unit.HasSpa(PilotAbility.FloatLikeButterfly) ||
                unit.EnvironmentMap?.CommandBattle?.CanUseCampaignEdge(unit, CampaignEdgeUse.CriticalReroll) == true) &&
                !trigger.EndsWith(" reroll", StringComparison.Ordinal))
                ReviewDice(trigger, reengineered, false, first, second, effect);
            Log($"{Name(unit)} critical ({trigger}, {modifier:+0;-0;0}): {first}+{second} → {effect}.",
                $"Critical table: {first}+{second}, IRA {ira:+0;-0;0}, CR{(reengineered ? " vs REL" : "")} {cr:+0;-0;0} = {total}. Effect: {effect}.");
            return effect;
        }

        internal void Apply(UnitRoster roster, Action<UnitState> removed, Action<UnitState> crashed, Action<UnitState> passengerChanged,
            bool maintenance = true)
        {
            if (maintenance) RestoreHarJel(roster);
            foreach (var entry in pending)
            {
                var unit = entry.Unit;
                if (!unit.IsDestroyed && !unit.Lethal && entry.Effect is Effect.MotiveLoss or Effect.MotiveHalf or Effect.MotiveStop)
                {
                    bool wasMobile = unit.PermanentGroundMove > 0;
                    int move = unit.GroundMove, tmm = unit.GroundTmm;
                    unit.ApplyMotiveHit(entry.Effect == Effect.MotiveStop ? 12 : entry.Effect == Effect.MotiveHalf ? 11 : 9);
                    Log(null, $"{Name(unit)} {entry.Effect} applied: MV {move} → {unit.GroundMove}, TMM {tmm} → {unit.GroundTmm}.");
                    if (wasMobile && unit.PermanentGroundMove == 0)
                    {
                        if (unit.Airborne)
                        {
                            Crash(unit);
                            crashed(unit);
                        }
                        else if (unit.WaterDepthOn(roster.Map[unit.Position]) >= unit.Definition.Profile.Height)
                            ExtraDamage(unit, "motive system sinking", true);
                    }
                }
                else ApplyEffect(unit, entry.Effect);
            }
            pending.Clear();
            criticalReviews.Clear();
            var destroyed = new List<UnitState>();
            foreach (var unit in roster.AllUnits)
                if (unit.IsDestroyed) destroyed.Add(unit);
            foreach (var unit in destroyed) Remove(roster, unit, removed, passengerChanged);
            if (maintenance)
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
                    Log($"{Name(unit)} HarJel restores {unit.Readout.Armor - armor} armor.");
                }
            }
        }

        internal void Crash(UnitState unit)
        {
            unit.Crash();
            Log($"{Name(unit)} crashes and is immobilized.");
            ExtraDamage(unit, "VTOL crash", true, barrierCheck: unit.Definition.Profile.HasAbility("BAR"));
            unit.MarkCrashLoss();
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
                    Log($"{Name(passenger)} evacuates the destroyed carrier.");
                    passengerChanged(passenger);
                    continue;
                }
                passenger.Destroy();
                Remove(roster, passenger, removed, passengerChanged);
            }
            Log($"{Name(unit)} destroyed.");
            removed(unit);
        }

        private void ApplyEffect(UnitState unit, Effect effect)
        {
            if (effect == Effect.None) return;
            if (unit.IsDestroyed)
            {
                Log(null, $"{Name(unit)}: queued {effect} has no effect on a destroyed unit.");
                return;
            }
            if (effect is Effect.Destroy or Effect.CrewKilled || (effect == Effect.Engine && unit.Readout.Received(CriticalKind.Engine) >= 1))
            {
                if (effect == Effect.Engine)
                    unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, critical: CriticalKind.Engine);
                unit.Destroy(effect == Effect.CrewKilled ? TacticalLoss.CrewKilled :
                    effect == Effect.Destroy ? TacticalLoss.CriticalDestroyed : TacticalLoss.None);
                return;
            }
            if (unit.Lethal)
            {
                Log(null, $"{Name(unit)}: queued {effect} has no effect once structure is depleted.");
                return;
            }
            if (effect == Effect.CrewStunned)
            {
                unit.StunCrew();
                Log($"{Name(unit)} crew will be stunned next turn.");
                return;
            }
            if (effect == Effect.Ammo)
            {
                var profile = unit.Definition.Profile;
                if (CombatGeometry.HasAbility(profile, "ENE") || CombatGeometry.HasAbility(profile, "CASEII"))
                    Log($"{Name(unit)} ignores the ammo hit.",
                        $"{(CombatGeometry.HasAbility(profile, "ENE") ? "ENE" : "CASEII")} prevents ammunition damage.");
                else if (CombatGeometry.HasAbility(profile, "CASE")) ExtraDamage(unit, "CASE", true);
                else unit.Destroy(TacticalLoss.Ammunition);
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
            int count = unit.Readout.Received(kind);
            int move = unit.GroundMove, jump = unit.JumpMove, tmm = unit.GroundTmm;
            unit.UpdateReadout(unit.Readout.Armor, unit.Readout.Structure, critical: kind);
            Log($"{Name(unit)} suffers {kind} critical.",
                $"{kind} count {count} → {unit.Readout.Received(kind)}. MV {move} → {unit.GroundMove}, jump {jump} → {unit.JumpMove}, TMM {tmm} → {unit.GroundTmm}.");
        }

        private static bool HasWeapon(UnitState unit)
        {
            for (var range = WeaponRange.Short; range <= WeaponRange.Long; range++)
            {
                if (unit.WeaponDamage(range).Present) return true;
                foreach (var code in RatedWeapons)
                    if (unit.AbilityDamage(code, range).Present) return true;
            }
            foreach (var artillery in unit.Definition.Artillery)
                if (unit.EffectiveWeaponDamage(new DamagePotential(artillery.Damage, artillery.Minimal)).Present ||
                    unit.EffectiveWeaponDamage(new DamagePotential(artillery.OuterDamage)).Present) return true;
            return false;
        }

        private void ExtraDamage(UnitState unit, string source, bool checkStructure, bool barrierCheck = false)
        {
            var hp = unit.Readout;
            Log($"{Name(unit)} takes one extra damage ({source}).",
                $"Armor {hp.Armor} → {Math.Max(0, hp.Armor - 1)}, structure {hp.Structure} → {Math.Max(0, hp.Structure - (hp.Armor > 0 ? 0 : 1))}.");
            if (hp.Armor > 0)
            {
                unit.UpdateReadout(hp.Armor - 1, hp.Structure);
                Allocated?.Invoke(unit, 1, 0);
                if (barrierCheck) ApplyEffect(unit, Roll(unit, "crash BAR"));
            }
            else if (hp.Structure <= 1)
            {
                if (hp.Structure > 0) Allocated?.Invoke(unit, 0, 1);
                unit.Destroy();
            }
            else
            {
                unit.UpdateReadout(0, hp.Structure - 1);
                Allocated?.Invoke(unit, 0, 1);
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
