using System;

namespace AlphaStrike.Battlefield
{
    public enum WeaponMode
    {
        Direct, Indirect, Autocannon, LongRangeMissiles, ShortRangeMissiles, Rear, Turret, Torpedo,
        Precision, LrmHeatSeeker, SrmHeatSeeker, Inferno, SemiGuidedLrm, SemiGuidedIndirect
    }

    public enum SpecialMunitions { None, Precision, HeatSeeker, Inferno, SemiGuided }

    internal readonly struct WeaponDefense
    {
        internal readonly bool Ballistic, Reactive, Reflective, Energy, Shield, Missile, FireResistant, HeatScale, PiercingEnergy;

        internal WeaponDefense(UnitState attacker, UnitState target, WeaponMode mode, bool front, bool flakAvailable)
        {
            var profile = attacker.Definition.Profile;
            var enemy = target?.Definition.Profile;
            bool missiles = mode is WeaponMode.Indirect or WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles or
                WeaponMode.LrmHeatSeeker or WeaponMode.SrmHeatSeeker or WeaponMode.Inferno or
                WeaponMode.SemiGuidedLrm or WeaponMode.SemiGuidedIndirect ||
                mode == WeaponMode.Direct && (profile.HasRatedAbility("IF") || profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM"));
            bool ballistic = missiles || (mode is WeaponMode.Autocannon or WeaponMode.Precision) || mode == WeaponMode.Direct &&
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

        internal string Labels => $"{(Ballistic ? " BRA" : "")}{(Reactive ? " RCA" : "")}" +
            $"{(Reflective ? " RFA" : "")}{(Shield ? " SHLD" : "")}{(Missile ? " AMS" : "")}{(FireResistant ? " FR" : "")}";

        internal bool ChangesDamage => Ballistic || Reactive || Reflective || Shield || Missile;

        internal (int Damage, int Heat) Resolve(int damage, int nearFlak, int heat)
        {
            if (FireResistant) heat = 0;
            if (Reflective && heat > 0) heat = Math.Max(1, heat / 2);
            bool heatAttack = heat > 0;
            if (Reactive) nearFlak = HalfUp(nearFlak);
            int total = damage + nearFlak;
            if (Ballistic) total = HalfUp(total);
            if (Reflective && Energy && total > 0) total = Math.Max(1, total / 2);
            // The HT component of a successful standard attack is separate from its regular damage.
            if (!HeatScale) { total += heat; heat = 0; }
            if (Reflective && !Energy && total > 0 && damage + nearFlak > 0) total = Math.Max(1, total - 1);
            if (Missile && total > 0) total = Math.Max(1, total - 1);
            if (Shield && !heatAttack) total = Math.Max(0, total - 1);
            return (total, heat);
        }

        internal static int Physical(UnitState target, int damage, bool selfDfa = false, bool otherSelf = false)
        {
            if (damage == 0) return 0;
            if (target.HasArmorAbility("RFA") && !selfDfa && !otherSelf) damage *= 2;
            if (target.HasArmorAbility("IRA") && !otherSelf) damage = Math.Max(1, damage - 1);
            if (target.Definition.Profile.HasAbility("SHLD") && !selfDfa && !otherSelf) damage = Math.Max(0, damage - 1);
            return damage;
        }

        private static int HalfUp(int points) => points / 2 + points % 2;
    }

    internal static class ArmorAbilities
    {
        internal static bool HasArmorAbility(this UnitState unit, string code) =>
            unit?.ArmorAbilitiesActive == true && unit.Definition.Profile?.HasAbility(code) == true;
    }
}
