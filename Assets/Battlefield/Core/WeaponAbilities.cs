using System;

namespace AlphaStrike.Battlefield
{
    public enum WeaponMode
    {
        Direct, Indirect, Autocannon, LongRangeMissiles, ShortRangeMissiles, Rear, Turret, Torpedo,
        Precision, LrmHeatSeeker, SrmHeatSeeker, Inferno, SemiGuidedLrm, SemiGuidedIndirect,
        ArmorPiercing, AcFlak, AcFlechette, LrmDeadFire, SrmDeadFire, LrmListenKill, SrmListenKill,
        TandemCharge, LrmMagneticPulse, SrmMagneticPulse, AcTracer, Tracer, SwarmWeapons, SwarmLrm, SwarmIWeapons, SwarmILrm
    }

    public enum SpecialMunitions
    {
        None, Precision, HeatSeeker, Inferno, SemiGuided, ArmorPiercing, AcFlak, Flechette,
        DeadFire, ListenKill, TandemCharge, MagneticPulse, Tracer, Swarm, SwarmI
    }

    internal static class AlternateAmmunition
    {
        internal static SpecialMunitions Type(WeaponMode mode) => mode switch
        {
            WeaponMode.AcTracer or WeaponMode.Tracer => SpecialMunitions.Tracer,
            WeaponMode.SwarmWeapons or WeaponMode.SwarmLrm => SpecialMunitions.Swarm,
            WeaponMode.SwarmIWeapons or WeaponMode.SwarmILrm => SpecialMunitions.SwarmI,
            WeaponMode.Precision => SpecialMunitions.Precision,
            WeaponMode.LrmHeatSeeker or WeaponMode.SrmHeatSeeker => SpecialMunitions.HeatSeeker,
            WeaponMode.Inferno => SpecialMunitions.Inferno,
            WeaponMode.SemiGuidedLrm or WeaponMode.SemiGuidedIndirect => SpecialMunitions.SemiGuided,
            WeaponMode.ArmorPiercing => SpecialMunitions.ArmorPiercing,
            WeaponMode.AcFlak => SpecialMunitions.AcFlak,
            WeaponMode.AcFlechette => SpecialMunitions.Flechette,
            WeaponMode.LrmDeadFire or WeaponMode.SrmDeadFire => SpecialMunitions.DeadFire,
            WeaponMode.LrmListenKill or WeaponMode.SrmListenKill => SpecialMunitions.ListenKill,
            WeaponMode.TandemCharge => SpecialMunitions.TandemCharge,
            WeaponMode.LrmMagneticPulse or WeaponMode.SrmMagneticPulse => SpecialMunitions.MagneticPulse,
            _ => SpecialMunitions.None
        };

        internal static bool IsSwarm(WeaponMode mode) => Type(mode) is SpecialMunitions.Swarm or SpecialMunitions.SwarmI;

        internal static bool UsesFullProfile(WeaponMode mode) => mode is WeaponMode.Direct or WeaponMode.Tracer or
            WeaponMode.SwarmWeapons or WeaponMode.SwarmIWeapons;

        internal static bool Fitted(UnitState attacker, WeaponMode mode) =>
            !attacker.Definition.Profile.IsInfantry && attacker.Definition.Munitions == Type(mode);
    }

    internal struct WeaponDefense
    {
        internal readonly bool Ballistic, Reactive, Reflective, Energy, Shield, FireResistant, HeatScale, PiercingEnergy;
        private bool Missile, PointDefense, AlliedRams;

        internal WeaponDefense(UnitState attacker, UnitState target, WeaponMode mode, bool front, bool flakAvailable)
        {
            var profile = attacker.Definition.Profile;
            var enemy = target?.Definition.Profile;
            this = default;
            bool missiles = EligibleMissiles(attacker, mode);
            bool ballistic = missiles || (mode is WeaponMode.Autocannon or WeaponMode.Precision or WeaponMode.ArmorPiercing or
                WeaponMode.AcFlak or WeaponMode.AcFlechette or WeaponMode.AcTracer) || AlternateAmmunition.UsesFullProfile(mode) &&
                (profile.HasRatedAbility("AC") || profile.HasRatedAbility("FLK") || profile.HasRatedAbility("IATM"));
            Ballistic = ballistic && target.HasArmorAbility("BRA");
            Reactive = flakAvailable && target.HasArmorAbility("RCA");
            Reflective = target.HasArmorAbility("RFA") && !profile.HasAbility("REL");
            Energy = profile.HasAbility("ENE");
            PiercingEnergy = profile.HasAbility("REL");
            Shield = mode is not (WeaponMode.Indirect or WeaponMode.SemiGuidedIndirect) && enemy?.HasAbility("SHLD") == true;
            Missile = missiles && (front && enemy?.HasAbility("AMS") == true || enemy?.HasTurretAbility("AMS") == true);
            FireResistant = enemy?.HasAbility("FR") == true;
            HeatScale = target?.TracksHeat == true;
        }

        internal static bool EligibleMissiles(UnitState attacker, WeaponMode mode)
        {
            var profile = attacker?.Definition.Profile;
            return profile != null && (mode is WeaponMode.Indirect or WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles or
                WeaponMode.LrmHeatSeeker or WeaponMode.SrmHeatSeeker or WeaponMode.Inferno or
                WeaponMode.SemiGuidedLrm or WeaponMode.SemiGuidedIndirect or WeaponMode.LrmDeadFire or
                WeaponMode.SrmDeadFire or WeaponMode.LrmListenKill or WeaponMode.SrmListenKill or WeaponMode.TandemCharge or
                WeaponMode.LrmMagneticPulse or WeaponMode.SrmMagneticPulse or WeaponMode.SwarmLrm or WeaponMode.SwarmILrm ||
                (mode is WeaponMode.Direct or WeaponMode.Tracer) && (profile.HasRatedAbility("IF") || profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM")));
        }

        internal WeaponDefense WithPointDefense(bool alliedRams)
        {
            var defense = this;
            if (alliedRams) defense.AlliedRams = true;
            else defense.PointDefense = true;
            return defense;
        }

        internal string Labels => $"{(Ballistic ? " BRA" : "")}{(Reactive ? " RCA" : "")}" +
            $"{(Reflective ? " RFA" : "")}{(Shield ? " SHLD" : "")}{(Missile ? " AMS" : "")}{(PointDefense ? " point defense" : "")}{(AlliedRams ? " allied RAMS" : "")}{(FireResistant ? " FR" : "")}";

        internal bool ChangesDamage => Ballistic || Reactive || Reflective || Shield || Missile || PointDefense || AlliedRams;

        internal (int Damage, int Heat) Resolve(int damage, int nearFlak, int heat, Action<string> trace = null)
        {
            if (FireResistant) heat = Step(heat, 0, "FR heat immunity", trace);
            if (Reflective && heat > 0) heat = Step(heat, Math.Max(1, heat / 2), "RFA heat halved (minimum 1)", trace);
            bool heatAttack = heat > 0;
            if (Reactive) nearFlak = Step(nearFlak, HalfUp(nearFlak), "RCA FLK damage halved (round up)", trace);
            int total = damage + nearFlak;
            trace?.Invoke($"Damage pool: {damage} ordinary + {nearFlak} FLK = {total}.");
            if (Ballistic) total = Step(total, HalfUp(total), "BRA ballistic damage halved (round up)", trace);
            if (Reflective && Energy && total > 0)
                total = Step(total, Math.Max(1, total / 2), "RFA energy damage halved (minimum 1)", trace);
            // The HT component of a successful standard attack is separate from its regular damage.
            if (!HeatScale)
            {
                if (heat > 0) total = Step(total, total + heat, $"HT converted to {heat} damage (target has no heat scale)", trace);
                heat = 0;
            }
            if (Reflective && !Energy && total > 0 && damage + nearFlak > 0)
                total = Step(total, Math.Max(1, total - 1), "RFA non-energy damage −1 (minimum 1)", trace);
            if ((Missile || PointDefense) && total > 0)
                total = Step(total, Math.Max(1, total - 1), PointDefense ? "Point defense (AMS rule, minimum 1)" : "AMS damage −1 (minimum 1)", trace);
            if (AlliedRams && total > 0) total = Step(total, total - 1, "Allied RAMS damage −1", trace);
            if (Shield && !heatAttack) total = Step(total, Math.Max(0, total - 1), "SHLD damage −1", trace);
            return (total, heat);
        }

        private static int Step(int before, int after, string source, Action<string> trace)
        {
            trace?.Invoke($"{source}: {before} → {after}.");
            return after;
        }

        internal static int Physical(UnitState target, int damage, bool selfDfa = false, bool otherSelf = false)
            => Physical(target, damage, out _, selfDfa, otherSelf);

        internal static int Physical(UnitState target, int damage, out PhysicalDefenseSteps steps, bool selfDfa = false, bool otherSelf = false)
        {
            int reflective = damage != 0 && target.HasArmorAbility("RFA") && !selfDfa && !otherSelf ? damage * 2 : damage;
            int impact = damage != 0 && target.HasArmorAbility("IRA") && !otherSelf ? Math.Max(1, reflective - 1) : reflective;
            int shield = damage != 0 && target.Definition.Profile.HasAbility("SHLD") && !selfDfa && !otherSelf ? Math.Max(0, impact - 1) : impact;
            steps = new PhysicalDefenseSteps(damage, reflective, impact, shield);
            return shield;
        }

        private static int HalfUp(int points) => points / 2 + points % 2;
    }

    internal static class ArmorAbilities
    {
        internal static bool HasArmorAbility(this UnitState unit, string code) =>
            unit?.ArmorAbilitiesActive == true && unit.Definition.Profile?.HasAbility(code) == true;
    }
}
