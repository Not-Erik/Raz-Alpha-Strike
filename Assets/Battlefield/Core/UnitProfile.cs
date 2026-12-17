using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum UnitKind { BattleMech }
    public enum HeatStage { Cool, One, Two, Three, Shutdown }
    public enum CriticalKind { Engine, FireControl, Movement, Weapon }

    public sealed class AbilityTag
    {
        public string Code { get; }
        public string Explanation { get; }

        public AbilityTag(string code, string explanation)
        {
            Code = code;
            Explanation = explanation;
        }
    }

    public sealed class UnitProfile
    {
        public string Variant { get; }
        public UnitKind Kind { get; }
        public bool IsPrototype { get; }
        public int Pv { get; }
        public int Skill { get; }
        public int Size { get; }
        public int Tmm { get; }
        public string ShortDamage { get; }
        public string MediumDamage { get; }
        public string LongDamage { get; }
        public int Overheat { get; }
        public int Armor { get; }
        public int Structure { get; }
        public IReadOnlyList<AbilityTag> Sua { get; }
        internal int JumpTmmAdjustment { get; }
        public IReadOnlyList<AbilityTag> Spa { get; }

        public UnitProfile(string variant, UnitKind kind, bool prototype, int pv, int skill, int size, int tmm,
            string shortDamage, string mediumDamage, string longDamage, int overheat, int armor, int structure,
            AbilityTag[] sua = null, AbilityTag[] spa = null)
        {
            if (armor < 0 || structure < 0) throw new ArgumentOutOfRangeException(nameof(armor));
            if (kind != UnitKind.BattleMech) throw new ArgumentOutOfRangeException(nameof(kind));
            Variant = variant;
            Kind = kind;
            IsPrototype = prototype;
            Pv = pv;
            Skill = skill;
            Size = size;
            Tmm = tmm;
            ShortDamage = shortDamage;
            MediumDamage = mediumDamage;
            LongDamage = longDamage;
            Overheat = overheat;
            Armor = armor;
            Structure = structure;
            Sua = Array.AsReadOnly(sua == null ? Array.Empty<AbilityTag>() : (AbilityTag[])sua.Clone());
            foreach (var tag in Sua)
            {
                string code = tag.Code;
                if (code == null || code.Length <= 4 || !int.TryParse(code.AsSpan(4), out int rating) || rating < 0)
                    continue;
                if (code.StartsWith("JMPS", StringComparison.Ordinal)) JumpTmmAdjustment += rating;
                if (code.StartsWith("JMPW", StringComparison.Ordinal)) JumpTmmAdjustment -= rating;
            }
            Spa = Array.AsReadOnly(spa == null ? Array.Empty<AbilityTag>() : (AbilityTag[])spa.Clone());
        }

        // AS:CE BattleMech engine hits have a terminal second hit. The other
        // counters accumulate; having a floor on their effects is not a hit cap.
        public int? CriticalLimit(CriticalKind kind) => Kind switch
        {
            UnitKind.BattleMech when kind == CriticalKind.Engine => 2,
            UnitKind.BattleMech when (uint)kind < 4 => null,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    public readonly struct UnitReadout
    {
        public int Armor { get; }
        public int Structure { get; }
        public HeatStage Heat { get; }
        private readonly int engine, fireControl, movement, weapon;

        // A display snapshot, with no damage, turn or heat-resolution logic.
        public UnitReadout(UnitProfile profile, int armor, int structure, HeatStage heat = HeatStage.Cool,
            int engine = 0, int fireControl = 0, int movement = 0, int weapon = 0, int? maxArmor = null, int? maxStructure = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (armor < 0 || armor > (maxArmor ?? profile.Armor) || structure < 0 || structure > (maxStructure ?? profile.Structure))
                throw new ArgumentOutOfRangeException(nameof(armor));
            if ((uint)heat > (uint)HeatStage.Shutdown) throw new ArgumentOutOfRangeException(nameof(heat));
            ValidateCritical(profile, CriticalKind.Engine, engine);
            ValidateCritical(profile, CriticalKind.FireControl, fireControl);
            ValidateCritical(profile, CriticalKind.Movement, movement);
            ValidateCritical(profile, CriticalKind.Weapon, weapon);
            Armor = armor;
            Structure = structure;
            Heat = heat;
            this.engine = engine;
            this.fireControl = fireControl;
            this.movement = movement;
            this.weapon = weapon;
        }

        public int Received(CriticalKind kind) => kind switch
        {
            CriticalKind.Engine => engine,
            CriticalKind.FireControl => fireControl,
            CriticalKind.Movement => movement,
            CriticalKind.Weapon => weapon,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        private static void ValidateCritical(UnitProfile profile, CriticalKind kind, int received)
        {
            int? limit = profile.CriticalLimit(kind);
            if (received < 0 || (limit.HasValue && received > limit.Value))
                throw new ArgumentOutOfRangeException(nameof(received));
        }
    }
}
