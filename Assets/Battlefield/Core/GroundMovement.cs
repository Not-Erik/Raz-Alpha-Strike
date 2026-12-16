using System;

namespace AlphaStrike.Battlefield
{
    // Ground BattleMech subset. Costs and allowance are kept in inches.
    public static class GroundMovement
    {
        public static bool TryCost(Tile from, Tile to, out int inches)
        {
            inches = 0;
            long rise = Math.Abs((long)to.Elevation - from.Elevation);
            if (rise > 2) return false;
            int rate = to.TerrainId switch
            {
                "clear" => 1,
                "woods" or "rough" => 2,
                "water" when to.Elevation == 0 => 1,
                "water" when to.Elevation == -1 => 2,
                "water" when to.Elevation < -1 => 4,
                _ => 0
            };
            if (rate == 0) return false;
            inches = 2 * rate + 2 * (int)rise;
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
