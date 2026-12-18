using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum UnitKind { BattleMech, IndustrialMech, CombatVehicle, SupportVehicle, Vtol, ConventionalInfantry, BattleArmor }
    public enum GroundMotive { Mech, Tracked, Wheeled, Hover, Vtol, Foot, Motorized }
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
        public GroundMotive Motive { get; }
        public bool IsMech => Kind is UnitKind.BattleMech or UnitKind.IndustrialMech;
        public bool IsVehicle => Kind is UnitKind.CombatVehicle or UnitKind.SupportVehicle or UnitKind.Vtol;
        public bool IsVtol => Motive == GroundMotive.Vtol;
        public bool TracksHeat => IsMech;
        public bool IsInfantry => Kind is UnitKind.ConventionalInfantry or UnitKind.BattleArmor;
        public bool HasFacing => !IsInfantry;
        public bool SupportsGroundBattle => IsMech || IsVehicle || IsInfantry;
        public int Height => IsMech || HasAbility("LG") || HasAbility("VLG") || HasAbility("SLG") ? 2 : 1;
        public int FireControlPenalty => HasAbility("AFC") ? 0 : Kind switch
        {
            UnitKind.IndustrialMech => 1,
            UnitKind.SupportVehicle => HasAbility("BFC") ? 1 : 2,
            _ => 0
        };
        public bool HasAbility(string code)
        {
            foreach (var tag in Sua)
                if (tag.Code == code) return true;
            return false;
        }

        internal bool HasAnyAbility(string a, string b, string c = null, string d = null, string e = null, string f = null)
        {
            foreach (var tag in Sua)
                if (tag.Code is { } code && (code == a || code == b || code == c || code == d || code == e || code == f)) return true;
            return false;
        }

        public bool HasRatedAbility(string code) =>
            RangeAbility(code, WeaponRange.Short).Present || RangeAbility(code, WeaponRange.Medium).Present ||
            RangeAbility(code, WeaponRange.Long).Present;

        internal bool HasTurretAbility(string code)
        {
            foreach (var tag in Sua)
            {
                if (tag.Code?.StartsWith("TUR(", StringComparison.Ordinal) != true || !tag.Code.EndsWith(")", StringComparison.Ordinal))
                    continue;
                var contents = tag.Code.AsSpan(4, tag.Code.Length - 5);
                while (!contents.IsEmpty)
                {
                    int comma = contents.IndexOf(',');
                    var entry = (comma < 0 ? contents : contents[..comma]).Trim();
                    if (entry.SequenceEqual(code)) return true;
                    if (comma < 0) break;
                    contents = contents[(comma + 1)..];
                }
            }
            return false;
        }

        internal DamagePotential RangeAbility(string code, WeaponRange range)
        {
            if (range == WeaponRange.Outside) return default;
            foreach (var tag in Sua)
            {
                if (tag.Code == null || !tag.Code.StartsWith(code, StringComparison.Ordinal)) continue;
                var values = tag.Code.AsSpan(code.Length).Trim();
                if (!values.IsEmpty && values[0] == '(' && values[^1] == ')') values = values[1..^1];
                if (code == "IF") return DamagePotential.Parse(values);
                int extra = values.IndexOf(',');
                if (extra >= 0) values = values[..extra];
                if (values.IsEmpty || (!char.IsDigit(values[0]) && values[0] is not ('-' or '–' or '—'))) continue;
                for (int index = 0; index < (int)range; index++)
                {
                    int slash = values.IndexOf('/');
                    if (slash < 0) return default;
                    values = values[(slash + 1)..];
                }
                int end = values.IndexOf('/');
                return DamagePotential.Parse(end < 0 ? values : values[..end]);
            }
            return default;
        }

        public bool AllowsPhysical(PhysicalAttackIntent intent) => intent switch
        {
            PhysicalAttackIntent.Charge => IsMech || IsVehicle && !IsVtol,
            PhysicalAttackIntent.Dfa => IsMech,
            PhysicalAttackIntent.Standard => IsMech && !HasAbility("MEL"),
            PhysicalAttackIntent.Mel => (IsMech || IsVehicle) && HasAbility("MEL"),
            PhysicalAttackIntent.AntiMech => IsInfantry && HasAbility("AM"),
            _ => false
        };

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
        public PilotTraining PilotTraining { get; }

        public UnitProfile(string variant, UnitKind kind, bool prototype, int pv, int skill, int size, int tmm,
            string shortDamage, string mediumDamage, string longDamage, int overheat, int armor, int structure,
            AbilityTag[] sua = null, AbilityTag[] spa = null, GroundMotive motive = GroundMotive.Mech)
        {
            if (armor < 0 || structure < 0) throw new ArgumentOutOfRangeException(nameof(armor));
            if (!Enum.IsDefined(typeof(UnitKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (!Enum.IsDefined(typeof(GroundMotive), motive)) throw new ArgumentOutOfRangeException(nameof(motive));
            Variant = variant;
            Kind = kind;
            Motive = motive == GroundMotive.Mech && IsInfantry ? GroundMotive.Foot :
                kind == UnitKind.Vtol && motive == GroundMotive.Mech ? GroundMotive.Vtol : motive;
            if (kind == UnitKind.Vtol && !IsVtol) throw new ArgumentException("VTOL requires v movement.", nameof(motive));
            if (SupportsGroundBattle && (IsMech != (Motive == GroundMotive.Mech) ||
                IsInfantry != (Motive is GroundMotive.Foot or GroundMotive.Motorized)))
                throw new ArgumentException("Ground motive must match unit type.", nameof(motive));
            IsPrototype = prototype;
            Pv = pv;
            Skill = skill;
            Size = size;
            Tmm = tmm;
            ShortDamage = shortDamage;
            MediumDamage = mediumDamage;
            LongDamage = longDamage;
            Overheat = TracksHeat ? overheat : 0;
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
            PilotTraining = PilotRules.Evaluate(this);
        }

        public bool TracksCritical(CriticalKind kind) => !IsInfantry && SupportsGroundBattle &&
            (uint)kind < 4 && !(IsVehicle && kind == CriticalKind.Movement);
        public int? CriticalLimit(CriticalKind kind) => TracksCritical(kind) ?
            (kind == CriticalKind.Engine ? 2 : null) : 0;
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
            Heat = profile.TracksHeat ? heat : HeatStage.Cool;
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
