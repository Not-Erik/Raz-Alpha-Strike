using System;

namespace AlphaStrike.Battlefield
{
    // The hex adapter charges two inches at the destination rate plus the level change.
    public static class GroundMovement
    {
        public static bool TryCost(Tile from, Tile to, out int inches) => TryCost(from, to, null, out inches);

        public static int Level(Tile tile, UnitProfile profile) =>
            tile.TerrainId == "water" && (profile?.Motive == GroundMotive.Hover || profile?.IsVtol == true) ? tile.WaterSurface : tile.Elevation;

        internal static int WaterDepth(Tile tile, UnitProfile profile) => tile.TerrainId == "water"
            ? (int)Math.Clamp((long)tile.WaterSurface - Level(tile, profile), 0, int.MaxValue) : 0;

        internal static bool CanOccupy(Tile tile, UnitProfile profile)
        {
            if (profile?.IsVtol == true) return VtolRoutes.SafeLanding(tile, profile);
            if (profile?.IsInfantry == true) return tile.BuildingHeight == 0 && WaterDepth(tile, profile) == 0;
            var motive = profile?.Motive ?? GroundMotive.Mech;
            if (tile.TerrainId == "woods" && motive is GroundMotive.Wheeled or GroundMotive.Hover ||
                tile.TerrainId == "rough" && motive == GroundMotive.Wheeled) return false;
            int depth = WaterDepth(tile, profile);
            if (depth == 0 || profile == null) return true;
            if (profile.HasAbility("SEAL")) return true;
            return !profile.IsVehicle && !(profile.Kind == UnitKind.IndustrialMech && depth >= 2) &&
                !profile.HasAbility("EE") && !profile.HasAbility("FC");
        }

        public static bool TryCost(Tile from, Tile to, UnitProfile profile, out int inches)
        {
            inches = 0;
            if (profile?.IsVtol == true) return false;
            bool limitedSlope = profile?.IsVehicle == true || profile?.IsInfantry == true;
            long rise = Math.Abs((long)Level(to, profile) - Level(from, profile));
            if (rise > (limitedSlope ? 1 : 2) || !CanOccupy(to, profile)) return false;
            int depth = WaterDepth(to, profile);
            int rate = to.TerrainId switch
            {
                "clear" => profile?.Kind == UnitKind.SupportVehicle && profile.Motive == GroundMotive.Wheeled && !profile.HasAbility("ORO") ? 2 : 1,
                "woods" when profile?.IsInfantry == true => 1,
                "woods" or "rough" => 2,
                "water" => depth == 0 ? 1 : depth == 1 ? 2 : 4,
                _ => 0
            };
            if (rate == 0) return false;
            inches = 2 * rate + (limitedSlope ? 4 : 2) * (int)rise;
            return true;
        }

        public static HexDirection SnapFacing(double x, double z, HexDirection previous, double deadZone)
        {
            if (x * x + z * z <= deadZone * deadZone) return previous;
            int sector = (int)Math.Floor(Math.Atan2(x, z) / (Math.PI / 3) + 0.5);
            return (HexDirection)((sector + 6) % 6);
        }
    }
}
