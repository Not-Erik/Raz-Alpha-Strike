using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    [Flags]
    public enum PilotAbility
    {
        None = 0, JumpingJack = 1 << 0, Sniper = 1 << 1, RangeMasterMedium = 1 << 2,
        RangeMasterLong = 1 << 3, Sandblaster = 1 << 4, ClusterHitter = 1 << 5,
        MeleeSpecialist = 1 << 6, MeleeMaster = 1 << 7, FistFire = 1 << 8,
        Zweihander = 1 << 9, Dodge = 1 << 10, Hopper = 1 << 11, NaturalGrace = 1 << 12,
        ForwardObserver = 1 << 13, ObliqueArtilleryman = 1 << 14, SpeedDemon = 1 << 15,
        ManeuveringAce = 1 << 16, FootCavalry = 1 << 17, Mountaineer = 1 << 18,
        HumanTro = 1 << 19, Swordsman = 1 << 20, Marksman = 1 << 21, Sharpshooter = 1 << 22,
        MultiTasker = 1 << 23, ObliqueAttacker = 1 << 24
    }

    public readonly struct PilotTraining
    {
        public PilotAbility ActiveAbilities { get; }
        public int Cost { get; }
        public string Restriction { get; }

        internal PilotTraining(PilotAbility active, int cost, string restriction = null)
        { ActiveAbilities = active; Cost = cost; Restriction = restriction; }
    }

    public static class PilotRules
    {
        private readonly struct Rule
        {
            internal readonly PilotAbility Ability;
            internal readonly int Cost;
            internal readonly string Description;
            internal Rule(PilotAbility ability, int cost, string description)
            { Ability = ability; Cost = cost; Description = description; }
        }
        private static readonly Dictionary<string, Rule> Rules = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Jumping Jack"] = new(PilotAbility.JumpingJack, 2, "Jumping weapon modifier is +1."),
            ["Sniper"] = new(PilotAbility.Sniper, 3, "Half the direct-fire range modifier beyond Short."),
            ["Range Master (Medium)"] = new(PilotAbility.RangeMasterMedium, 2, "Medium range TN −2. Short range TN +2."),
            ["Range Master (Long)"] = new(PilotAbility.RangeMasterLong, 2, "Long range TN −2. Short range TN +2."),
            ["Sandblaster"] = new(PilotAbility.Sandblaster, 2, "Qualifying standard attacks gain +2 damage at Short or +1 farther away."),
            ["Cluster Hitter"] = new(PilotAbility.ClusterHitter, 2, "Stationary qualifying missile, flak or torpedo attacks gain one damage."),
            ["Melee Specialist"] = new(PilotAbility.MeleeSpecialist, 1, "Physical attack TN −1."),
            ["Melee Master"] = new(PilotAbility.MeleeMaster, 2, "Successful physical attacks add half Size, rounded up."),
            ["Fist Fire"] = new(PilotAbility.FistFire, 2, "Standard and MEL attacks add half effective Short damage, rounded up."),
            ["Zweihander"] = new(PilotAbility.Zweihander, 2, "Standard and MEL physical attacks gain one damage."),
            ["Dodge"] = new(PilotAbility.Dodge, 2, "Incoming physical attacks have +2 TN."),
            ["Hopper"] = new(PilotAbility.Hopper, 1, "The first movement critical counts without reducing mobility."),
            ["Natural Grace"] = new(PilotAbility.NaturalGrace, 3, "360° weapon firing arc. Rear vulnerability is unchanged."),
            ["Forward Observer"] = new(PilotAbility.ForwardObserver, 1, "Firing does not penalize the indirect attacks this unit spots for."),
            ["Oblique Artilleryman"] = new(PilotAbility.ObliqueArtilleryman, 1, "Indirect and off-board artillery TN −1."),
            ["Oblique Attacker"] = new(PilotAbility.ObliqueAttacker, 1, "IF TN −1 with a spotter, or +2 in place of spotter modifiers without one."),
            ["Speed Demon"] = new(PilotAbility.SpeedDemon, 2, "Ground or VTOL MV +2 inches. Sprint allowance +4 inches. TMM is unchanged."),
            ["Maneuvering Ace"] = new(PilotAbility.ManeuveringAce, 2, "Reduce the woods movement surcharge by two inches per hex."),
            ["Foot Cavalry"] = new(PilotAbility.FootCavalry, 1, "Foot infantry gain two inches and pay less for woods and rough terrain."),
            ["Mountaineer"] = new(PilotAbility.Mountaineer, 3, "Reduce rough and elevation surcharges without changing passable slopes."),
            ["Human TRO"] = new(PilotAbility.HumanTro, 1, "Declare once per scenario before a weapon attack. A hit grants a critical check."),
            ["Swordsman"] = new(PilotAbility.Swordsman, 2, "Select +1 damage or an additional critical check on a successful MEL attack."),
            ["Marksman"] = new(PilotAbility.Marksman, 2, "Stationary weapon attacks halve damage. Margin 3+ grants an extra critical check."),
            ["Sharpshooter"] = new(PilotAbility.Sharpshooter, 4, "Stationary weapon attacks grant an extra critical check on margin 3+."),
            ["Multi-Tasker"] = new(PilotAbility.MultiTasker, 2, "MAR split fire ignores the secondary target TN penalty.")
        };

        public static AbilityTag Tag(string name) => Rules.TryGetValue(name, out var rule)
            ? new AbilityTag(name, $"{rule.Cost} {(rule.Cost == 1 ? "point" : "points")}. {rule.Description}")
            : throw new ArgumentException("Unknown supported SPA.", nameof(name));

        internal static PilotTraining Evaluate(UnitProfile profile)
        {
            if (profile.Spa.Count == 0) return default;
            var (maximum, budget) = profile.Skill switch
            {
                4 => (1, 2), 2 or 3 => (2, 4), 0 or 1 => (3, 6), _ => (0, 0)
            };
            int cost = 0;
            var active = PilotAbility.None;
            foreach (var tag in profile.Spa)
            {
                if (tag.Code == null || !Rules.TryGetValue(tag.Code, out var rule))
                    return new(PilotAbility.None, cost, $"Unsupported SPA: {tag.Code}.");
                if (!Eligible(profile, rule.Ability))
                    return new(PilotAbility.None, cost, $"{tag.Code} requires a compatible unit.");
                if ((active & rule.Ability) != 0)
                    return new(PilotAbility.None, cost, $"{tag.Code} is assigned twice.");
                active |= rule.Ability;
                cost += rule.Cost;
            }
            if (profile.Spa.Count > maximum || cost > budget)
                return new(PilotAbility.None, cost, $"Skill {profile.Skill} allows {maximum} SPA and {budget} points.");
            const PilotAbility rangeMasters = PilotAbility.RangeMasterMedium | PilotAbility.RangeMasterLong;
            const PilotAbility aimed = PilotAbility.Marksman | PilotAbility.Sharpshooter;
            if ((active & rangeMasters) == rangeMasters || (active & aimed) == aimed)
                return new(PilotAbility.None, cost, "Choose a single range specialty or aimed-fire ability.");
            return new(active, cost);
        }

        private static bool Eligible(UnitProfile profile, PilotAbility ability) => ability switch
        {
            PilotAbility.JumpingJack or PilotAbility.MeleeSpecialist or PilotAbility.MeleeMaster or PilotAbility.FistFire
                or PilotAbility.Zweihander or PilotAbility.Dodge or PilotAbility.Hopper or PilotAbility.NaturalGrace => profile.IsMech,
            PilotAbility.Swordsman => profile.IsMech && profile.HasAbility("MEL"),
            PilotAbility.FootCavalry => profile.Kind == UnitKind.ConventionalInfantry && profile.Motive == GroundMotive.Foot,
            _ => profile.SupportsGroundBattle
        };

        internal static int RangeModifier(UnitState attacker, WeaponRange range, bool indirect)
        {
            var factors = RangeFactors(attacker, range, indirect);
            return factors.Base + factors.Mastery + factors.Sniper;
        }

        internal static (int Base, int Mastery, int Sniper) RangeFactors(UnitState attacker, WeaponRange range, bool indirect)
        {
            int ordinary = range is WeaponRange.Medium or WeaponRange.Long ? (int)range * 2 : 0;
            if (range is WeaponRange.Extreme or WeaponRange.Horizon) return (range == WeaponRange.Extreme ? 6 : 8, 0, 0);
            bool sniper = !indirect && attacker.HasSpa(PilotAbility.Sniper);
            var mastery = range == WeaponRange.Medium ? PilotAbility.RangeMasterMedium : PilotAbility.RangeMasterLong;
            if (range is WeaponRange.Medium or WeaponRange.Long && attacker.HasSpa(mastery))
                return (ordinary, -2, sniper ? -(ordinary - 2) : 0);
            if (range == WeaponRange.Short && (attacker.HasSpa(PilotAbility.RangeMasterMedium) ||
                attacker.HasSpa(PilotAbility.RangeMasterLong))) return (ordinary, 2, 0);
            return (ordinary, 0, sniper ? ordinary / 2 - ordinary : 0);
        }

        internal static (int Sandblaster, int ClusterHitter) WeaponDamageBonuses(UnitState unit, WeaponMode mode, WeaponRange range)
        {
            var profile = unit.Definition.Profile;
            bool Rated(string code) => profile.RangeAbility(code, range).Present;
            int bonus = unit.HasSpa(PilotAbility.Sandblaster) && mode == WeaponMode.Direct &&
                (profile.HasRatedAbility("AC") || profile.HasRatedAbility("FLK") || profile.HasRatedAbility("IATM") ||
                 profile.HasRatedAbility("LRM") || profile.HasRatedAbility("SRM") || profile.HasRatedAbility("TOR"))
                ? range == WeaponRange.Short ? 2 : 1 : 0;
            if (!unit.HasSpa(PilotAbility.ClusterHitter) || !unit.StationaryThisTurn) return (bonus, 0);
            bool qualifying = mode switch
            {
                WeaponMode.Direct => Rated("FLK") || Rated("LRM") || Rated("SRM") || Rated("TOR"),
                WeaponMode.LongRangeMissiles or WeaponMode.ShortRangeMissiles or WeaponMode.Torpedo or
                WeaponMode.AcFlak or WeaponMode.AcFlechette or WeaponMode.LrmHeatSeeker or WeaponMode.SrmHeatSeeker or
                WeaponMode.LrmDeadFire or WeaponMode.SrmDeadFire or WeaponMode.LrmListenKill or WeaponMode.SrmListenKill or
                WeaponMode.SemiGuidedLrm or WeaponMode.TandemCharge or WeaponMode.Inferno => true,
                _ => false
            };
            return (bonus, qualifying ? 1 : 0);
        }
    }
}
