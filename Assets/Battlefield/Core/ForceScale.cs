namespace AlphaStrike.Battlefield
{
    public enum ForceScale { Custom, Scale1, Scale2, Scale3 }

    public readonly struct ForceScaleDefinition
    {
        public int TrackPv { get; }
        public int ContractPv { get; }
        public int CapacityHalfUnits { get; }
        public MapSize DefaultMap { get; }
        public int BaseBsp { get; }
        public int BonusBspLimit { get; }

        private ForceScaleDefinition(int scale, MapSize map) =>
            (TrackPv, ContractPv, CapacityHalfUnits, DefaultMap, BaseBsp, BonusBspLimit) =
            (100 * scale, 150 * scale, 8 * scale, map, 5 * scale, 10 * scale);

        public static ForceScaleDefinition? For(ForceScale scale) => scale switch
        {
            ForceScale.Scale1 => new ForceScaleDefinition(1, MapSize.Small),
            ForceScale.Scale2 => new ForceScaleDefinition(2, MapSize.Standard),
            ForceScale.Scale3 => new ForceScaleDefinition(3, MapSize.Large),
            _ => null
        };

        public int AvailableBsp(long usedPv) => BaseBsp +
            (int)System.Math.Min(BonusBspLimit, System.Math.Max(0L, TrackPv - System.Math.Max(0, usedPv)) / 3);

        public static int UnitCapacity(UnitProfile profile) => profile?.IsInfantry == true ? 1 : 2;
        public static string DisplayCapacity(int halfUnits) => (halfUnits / 2).ToString() + (halfUnits % 2 == 0 ? "" : ".5");
    }
}
