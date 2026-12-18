using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BuildingKind { Light, Medium, Heavy, Hardened, HeavyCastle, HardenedCastle }
    public enum BuildingPosition { Ground, Interior, Roof }

    public readonly struct BuildingProfile
    {
        public int MinimumCf { get; }
        public int DefaultCf { get; }
        public int MaximumCf { get; }
        public int MoveSurcharge { get; }
        public int? Capacity { get; }
        public int InfantryAbsorption { get; }
        public int UnitAbsorption { get; }
        public int CollapsePerFourLevels { get; }

        private BuildingProfile(int min, int standard, int max, int movement, int? capacity, int infantry, int other, int collapse)
        {
            (MinimumCf, DefaultCf, MaximumCf, MoveSurcharge, Capacity, InfantryAbsorption, UnitAbsorption, CollapsePerFourLevels) =
                (min, standard, max, movement, capacity, infantry, other, collapse);
        }

        public static BuildingProfile For(BuildingKind kind) => kind switch
        {
            BuildingKind.Light => new(1, 3, 5, 1, 2, 1, 0, 0),
            BuildingKind.Medium => new(2, 4, 8, 2, 4, 2, 1, 1),
            BuildingKind.Heavy => new(6, 12, 18, 3, 6, 3, 2, 2),
            BuildingKind.Hardened => new(10, 20, 40, 4, 8, 8, 4, 4),
            BuildingKind.HeavyCastle => new(40, 80, 120, 3, null, 10, 10, 10),
            BuildingKind.HardenedCastle => new(80, 160, 200, 4, null, 10, 10, 20),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    public abstract class BattlefieldStructure
    {
        public string Name { get; }
        public int MaxCf { get; }
        public int Cf { get; internal set; }
        public bool Collapsed => Cf == 0;
        public IReadOnlyList<Hex> Footprint { get; }

        protected BattlefieldStructure(string name, IReadOnlyList<Hex> footprint, int cf, int minimum, int maximum)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A structure name is required.", nameof(name));
            if (footprint == null || footprint.Count == 0) throw new ArgumentException("A structure needs a footprint.", nameof(footprint));
            if (cf < minimum || cf > maximum) throw new ArgumentOutOfRangeException(nameof(cf));
            Name = name;
            MaxCf = Cf = cf;
            Footprint = new List<Hex>(footprint).AsReadOnly();
        }
    }

    public sealed class BattlefieldBuilding : BattlefieldStructure
    {
        public BuildingKind Kind { get; }
        public BuildingProfile Profile => BuildingProfile.For(Kind);
        public int Height { get; }
        public bool IsWall { get; }
        public bool IsHangar { get; }
        public string Rubble => Kind >= BuildingKind.HeavyCastle ? "ultra-rubble" : "rubble";

        public BattlefieldBuilding(string name, BuildingKind kind, int height, IReadOnlyList<Hex> footprint,
            int? construction = null, bool wall = false, bool hangar = false)
            : base(name, footprint, construction ?? BuildingProfile.For(kind).DefaultCf,
                BuildingProfile.For(kind).MinimumCf, BuildingProfile.For(kind).MaximumCf)
        {
            if (height < 1) throw new ArgumentOutOfRangeException(nameof(height));
            Kind = kind;
            Height = height;
            IsWall = wall;
            IsHangar = hangar;
        }

        public int CollapseDamage(bool roof) => Profile.CollapsePerFourLevels * Math.Max(1, Height / 4) + (roof ? 1 : 0);
    }
}
