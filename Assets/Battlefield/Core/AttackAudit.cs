using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    internal readonly struct EnvironmentAttackFactors
    {
        private readonly BattlefieldWeather weather;
        private readonly BattlefieldLight light;
        private readonly int windForce, precipitation, wind, darkness, emi;
        private readonly int tracer;

        internal EnvironmentAttackFactors(BattlefieldWeather weather, int precipitation, int windForce, int wind,
            BattlefieldLight light, int darkness, int emi, int tracer = 0)
        {
            this.weather = weather;
            this.precipitation = precipitation;
            this.light = light;
            this.windForce = windForce;
            this.wind = wind;
            this.darkness = darkness;
            this.emi = emi;
            this.tracer = tracer;
        }

        internal EnvironmentAttackFactors WithTracer() => new(weather, precipitation, windForce, wind,
            light, darkness, emi, Math.Min(1, darkness));

        internal int Total => precipitation + wind + darkness + emi - tracer;

        internal void Append(List<string> terms, int smoke)
        {
            AttackAudit.Add(terms, weather.ToString(), precipitation);
            AttackAudit.Add(terms, $"wind force {windForce}", wind);
            AttackAudit.Add(terms, $"{light} darkness", darkness);
            AttackAudit.Add(terms, "Tracer ammunition", -tracer);
            AttackAudit.Add(terms, "EMI", emi);
            AttackAudit.Add(terms, "intervening smoke", smoke);
        }
    }

    internal readonly struct TargetAttackFactors
    {
        private readonly int movement, jump, jumpJets, air, armor, drop, deck, fieldworks, hullDown, command;

        internal TargetAttackFactors(int movement, int jump, int jumpJets, int air, int armor, int drop, int deck = 0, int fieldworks = 0, int hullDown = 0, int command = 0)
        {
            this.movement = movement;
            this.jump = jump;
            this.jumpJets = jumpJets;
            this.air = air;
            this.armor = armor;
            this.drop = drop;
            this.deck = deck;
            this.fieldworks = fieldworks;
            this.hullDown = hullDown;
            this.command = command;
        }

        internal int Total => movement + jump + jumpJets + air + armor + drop + deck + fieldworks + hullDown + command;

        internal void Append(List<string> terms)
        {
            AttackAudit.Add(terms, "target movement / immobile", movement);
            AttackAudit.Add(terms, "target jumped", jump);
            AttackAudit.Add(terms, "JMPW/JMPS", jumpJets);
            AttackAudit.Add(terms, "target airborne", air);
            AttackAudit.Add(terms, "battle armor target", armor);
            AttackAudit.Add(terms, "airborne dismount", drop);
            AttackAudit.Add(terms, "hitting the deck", deck);
            AttackAudit.Add(terms, "fieldworks", fieldworks);
            AttackAudit.Add(terms, "hull down (front/side)", hullDown);
            AttackAudit.Add(terms, "Berserkers target movement", command);
        }
    }

    internal readonly struct WeaponAttackFactors
    {
        internal readonly DamagePotential Printed, Effective, WithAmmunition;
        internal readonly string Code;
        internal readonly SpecialMunitions Ammunition;
        internal readonly int Movement, Heat, FireControl, Magnetic, Equipment, Shield, Rear, AmmoTn, WeaponHits, EngineHits, OriginalRange;
        internal readonly TargetAttackFactors Target;
        internal readonly bool JumpingJack, CampaignUnrearmed;
        internal readonly (int Before, DamagePotential BeforeHalving, DamagePotential Halved, int After)? EngineSteps;

        internal WeaponAttackFactors(DamagePotential printed, DamagePotential effective, DamagePotential withAmmunition,
            string code, SpecialMunitions ammunition, int movement, int heat, int fireControl, int magnetic, int equipment,
            int shield, int rear, int ammoTn, int weaponHits, int engineHits, TargetAttackFactors target, int originalRange,
            bool jumpingJack, (int Before, DamagePotential BeforeHalving, DamagePotential Halved, int After)? engineSteps,
            bool campaignUnrearmed = false)
        {
            Printed = printed;
            Effective = effective;
            WithAmmunition = withAmmunition;
            Code = code;
            Ammunition = ammunition;
            Movement = movement;
            Heat = heat;
            FireControl = fireControl;
            Magnetic = magnetic;
            Equipment = equipment;
            Shield = shield;
            Rear = rear;
            AmmoTn = ammoTn;
            WeaponHits = weaponHits;
            EngineHits = engineHits;
            Target = target;
            OriginalRange = originalRange;
            JumpingJack = jumpingJack;
            EngineSteps = engineSteps;
            CampaignUnrearmed = campaignUnrearmed;
        }
    }

    internal readonly struct PhysicalAttackFactors
    {
        internal readonly int Movement, Equipment, Special, InfantryAntiMech, IndustrialTsm, MeleeSpecialist, Mechanized, Dodge, DeckTn;
        internal readonly int BaseDamage, HalfTmm, KindDamage, JumpJets, HeatDamage, TsmDamage, Rear, MeleeMaster, FistFire, Zweihander, Swordsman;
        internal readonly int SelfHit, SelfMiss, RawHeat, Smoke;
        internal readonly TargetAttackFactors Target;
        internal readonly EnvironmentAttackFactors Environment;
        internal readonly PhysicalDefenseSteps Maximum, Minimum, SelfOnHit, SelfOnMiss;

        internal PhysicalAttackFactors((int Movement, int Equipment, int Special, int Infantry, int Itsm, int Specialist, int Mechanized, int Dodge, int DeckTn) tn,
            (int Base, int HalfTmm, int Kind, int Jets, int Heat, int Tsm, int Rear, int Master, int Fist, int Zwei, int Sword) damage,
            (int Hit, int Miss, int Heat) raw, TargetAttackFactors target, EnvironmentAttackFactors environment, int smoke,
            (PhysicalDefenseSteps Max, PhysicalDefenseSteps Min, PhysicalDefenseSteps Hit, PhysicalDefenseSteps Miss) defenses)
        {
            (Movement, Equipment, Special, InfantryAntiMech, IndustrialTsm, MeleeSpecialist, Mechanized, Dodge, DeckTn) = tn;
            (BaseDamage, HalfTmm, KindDamage, JumpJets, HeatDamage, TsmDamage, Rear, MeleeMaster, FistFire, Zweihander, Swordsman) = damage;
            (SelfHit, SelfMiss, RawHeat) = raw;
            Target = target;
            Environment = environment;
            Smoke = smoke;
            (Maximum, Minimum, SelfOnHit, SelfOnMiss) = defenses;
        }
    }

    internal readonly struct PhysicalDefenseSteps
    {
        private readonly int start, reflective, impact, shield;

        internal PhysicalDefenseSteps(int start, int reflective, int impact, int shield)
        {
            (this.start, this.reflective, this.impact, this.shield) = (start, reflective, impact, shield);
        }

        internal string Describe(string label) =>
            $"{label} damage {start}" + (start != reflective ? $" → {reflective} (RFA)" : "") +
            (reflective != impact ? $" → {impact} (IRA)" : "") + (impact != shield ? $" → {shield} (SHLD)" : "") + ".";
    }

    internal static class AttackAudit
    {
        internal static void Add(List<string> terms, string source, int amount)
        {
            if (amount != 0) terms.Add($"{source} {amount:+0;-0}");
        }

        internal static string TargetNumber(AttackPreview weapon)
        {
            var terms = new List<string> { $"base skill {weapon.Skill}" };
            var source = weapon.Audit;
            Add(terms, "attacker movement", source.Movement + (source.JumpingJack ? 1 : 0));
            if (source.JumpingJack) Add(terms, "Jumping Jack SPA", -1);
            Add(terms, "Jumping Jack Edge", weapon.CampaignJumpModifier);
            Add(terms, "Berserkers", weapon.CommandModifier);
            Add(terms, "attacker heat", source.Heat);
            Add(terms, "fire control criticals", source.FireControl);
            Add(terms, "magnetic pulse", source.Magnetic);
            Add(terms, "fire control equipment", source.Equipment);
            Add(terms, "attacker SHLD", source.Shield);
            Add(terms, "rear weapon mode", source.Rear);
            Add(terms, source.Ammunition.ToString(), source.AmmoTn);
            source.Target.Append(terms);
            Add(terms, "target STL", weapon.Stealth);
            if (weapon.NetworkRange is { } network)
                terms.Add($"C3 {network} range replaced {weapon.Range} (was {source.OriginalRange:+0;-0;0})");
            Add(terms, $"{weapon.NetworkRange ?? weapon.Range} range", weapon.RangeFactors.Base);
            Add(terms, "Range Master SPA", weapon.RangeFactors.Mastery);
            Add(terms, "Sniper SPA", weapon.RangeFactors.Sniper);
            Add(terms, "woods", weapon.Woods - weapon.FieldModifier);
            Add(terms, "planted fields", weapon.FieldModifier);
            if (weapon.RangeObserver is { } observer) terms.Add($"sensor LOS from {BattleDamage.Name(observer)}");
            Add(terms, "cover", weapon.Cover);
            Add(terms, "water", weapon.Water);
            Add(terms, "secondary target", weapon.Secondary);
            var spot = weapon.SpotterFactors;
            Add(terms, "indirect fire", weapon.Spotterless ? weapon.IndirectModifier : spot.Base);
            Add(terms, "spotter movement", spot.Movement);
            Add(terms, "spotter fired / failed TAG", spot.Activity);
            Add(terms, "attacker also spotting", weapon.SpottingPenalty);
            weapon.EnvironmentFactors.Append(terms, weapon.SmokeModifier);
            return $"TN calculation: {string.Join(", ", terms)} = {weapon.Number}." +
                (weapon.OrdinaryPointNumber == weapon.Number ? "" : $" Ordinary points use TN {weapon.OrdinaryPointNumber}.") +
                (weapon.AmmunitionTolerance == 0 ? "" : $" Ammunition tolerance: miss by up to {weapon.AmmunitionTolerance}.");
        }

        internal static string TargetNumber(PhysicalAttackPreview attack)
        {
            var factors = attack.Audit;
            var terms = new List<string> { $"base skill {attack.Skill}" };
            Add(terms, "attacker movement", factors.Movement);
            Add(terms, "fire control equipment", factors.Equipment);
            Add(terms, attack.Kind.ToString(), factors.Special);
            Add(terms, "conventional infantry Anti-Mech", factors.InfantryAntiMech);
            Add(terms, "Anti-Mech while hitting the deck", factors.DeckTn);
            Add(terms, "I-TSM", factors.IndustrialTsm);
            Add(terms, "Berserkers", attack.BerserkModifier);
            Add(terms, "Highlander Burial", attack.HighlanderModifier);
            Add(terms, "Anti-Mech Training", attack.AntiMechTrainingModifier);
            Add(terms, "Melee Specialist SPA", factors.MeleeSpecialist);
            factors.Target.Append(terms);
            Add(terms, "mechanized passenger", factors.Mechanized);
            Add(terms, "Dodge SPA", factors.Dodge);
            Add(terms, "woods", attack.Woods - attack.Fields);
            Add(terms, "planted fields", attack.Fields);
            Add(terms, "cover", attack.Cover);
            Add(terms, "water", attack.Water);
            factors.Environment.Append(terms, factors.Smoke);
            return $"TN calculation: {string.Join(", ", terms)} = {attack.Number}.";
        }

        internal static string PhysicalDamage(PhysicalAttackPreview attack)
        {
            var factors = attack.Audit;
            var terms = new List<string> { $"base {factors.BaseDamage} ({(attack.Kind == PhysicalAttackIntent.AntiMech ? "short weapon rating" : "size")})" };
            Add(terms, "half TMM", factors.HalfTmm);
            Add(terms, attack.Kind.ToString(), factors.KindDamage);
            Add(terms, "jump jet adjustment", factors.JumpJets);
            Add(terms, "HT converted to damage", factors.HeatDamage);
            Add(terms, "TSM / I-TSM", factors.TsmDamage);
            Add(terms, "rear", factors.Rear);
            Add(terms, "Melee Master SPA", factors.MeleeMaster);
            Add(terms, "Fist Fire SPA", factors.FistFire);
            Add(terms, "Zweihander SPA", factors.Zweihander);
            Add(terms, "Swordsman SPA", factors.Swordsman);
            return $"Physical profile: {string.Join(", ", terms)}. Self damage before defenses: {factors.SelfHit} on hit, {factors.SelfMiss} on miss." +
                (factors.RawHeat == attack.HeatOnHit ? "" : $" HT {factors.RawHeat} → {attack.HeatOnHit}.");
        }
    }
}
