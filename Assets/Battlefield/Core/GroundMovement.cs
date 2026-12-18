using System;

namespace AlphaStrike.Battlefield
{
    // The hex adapter charges two inches at the destination rate plus the level change.
    public static class GroundMovement
    {
        public static bool TryCost(Tile from, Tile to, out int inches) => TryCost(from, to, null, out inches);

        // The replacement p. 199 movement table gives tracked and wheeled AMP a +1 inch surface surcharge.
        internal static bool AmphibiousGround(UnitProfile profile) =>
            profile?.IsVehicle == true && profile.Motive is (GroundMotive.Tracked or GroundMotive.Wheeled) &&
            profile.HasAbility("AMP");

        private static bool UsesWaterSurface(UnitProfile profile) =>
            profile?.Motive is GroundMotive.Hover or GroundMotive.Vtol || AmphibiousGround(profile) ||
            profile?.HasAbility("UMU") == true;

        public static int Level(Tile tile, UnitProfile profile) =>
            tile.TerrainId == "water" && UsesWaterSurface(profile) ? tile.WaterSurface : tile.Elevation;

        internal static int WaterDepth(Tile tile, UnitProfile profile) => UsesWaterSurface(profile) ? 0 : tile.WaterDepth;

        internal static bool CanOccupy(Tile tile, UnitProfile profile)
        {
            if (tile.Wall || tile.TerrainId == "snow" && profile?.Motive == GroundMotive.Wheeled ||
                tile.TerrainId == "ultra-rough" && profile?.Motive == GroundMotive.Wheeled ||
                tile.TerrainId == "magma-crust" && (profile?.IsInfantry == true || profile?.Motive == GroundMotive.Wheeled) ||
                tile.TerrainId == "magma-liquid" && !(profile?.Kind == UnitKind.BattleMech ||
                    profile?.Kind == UnitKind.IndustrialMech && profile.HasAbility("SEAL"))) return false;
            if (profile?.IsVtol == true) return VtolRoutes.SafeLanding(tile, profile);
            if (profile?.IsInfantry == true)
                return (tile.BuildingHeight == 0 || tile.BuildingSurcharge > 0) && WaterDepth(tile, profile) == 0;
            var motive = profile?.Motive ?? GroundMotive.Mech;
            int density = AdvancedTerrain.Density(tile.TerrainId);
            if (density >= 3 || density > 0 && profile?.IsVehicle == true &&
                (density >= 2 || AdvancedTerrain.Jungle(tile.TerrainId) || motive != GroundMotive.Tracked)) return false;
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
                "paved" or "planted-fields" => 1,
                "woods" when profile?.IsInfantry == true => 1,
                "woods" or "rough" => 2,
                "ice" or "thin-ice" => profile?.Motive == GroundMotive.Hover ? 1 : 2,
                "rubble" or "gravel" or "rails" or "crater" => 2,
                "ultra-rough" => profile?.Kind == UnitKind.BattleMech && profile.HasAbility("LG") ? 2 : 3,
                "mud" or "snow" or "magma-liquid" => 2,
                "tundra" or "magma-crust" => 1,
                "swamp" or "quicksand" => profile?.IsMech != false ? 2 : 3,
                "sand" => profile?.IsInfantry == true || profile?.Motive == GroundMotive.Wheeled && !profile.HasAbility("DUN") ? 2 : 1,
                "ultra-rubble" => 3,
                "water" when AmphibiousGround(profile) => 2,
                "water" => depth == 0 ? 1 : depth == 1 ? 2 : 4,
                _ => 0
            };
            int density = AdvancedTerrain.Density(to.TerrainId);
            if (density > 0)
            {
                int surcharge = density + (AdvancedTerrain.Jungle(to.TerrainId) ? 1 : 0);
                if (profile?.IsInfantry == true && !AdvancedTerrain.Jungle(to.TerrainId) && density < 3 || profile?.Kind == UnitKind.BattleMech &&
                    profile.HasAbility("LG") && density < 3) surcharge--;
                rate = 1 + surcharge;
            }
            if (rate == 0) return false;
            if (to.RapidsFlow.HasValue) rate++;
            int structure = profile?.IsInfantry == true ? 0 : from.BuildingSurcharge + to.BuildingSurcharge;
            inches = 2 * rate + (limitedSlope ? 4 : 2) * (int)rise + structure;
            return true;
        }

        internal static bool TryUnitCost(Tile from, Tile to, UnitState unit, out int inches)
        {
            var profile = unit.Definition.Profile;
            if (!TryCost(from, to, profile, out inches)) return false;
            bool mountaineer = unit.HasSpa(PilotAbility.Mountaineer);
            if ((to.TerrainId == "woods" || AdvancedTerrain.Density(to.TerrainId) > 0) && profile?.IsInfantry != true && unit.HasSpa(PilotAbility.ManeuveringAce))
                inches -= 2;
            if (to.TerrainId == "rough" && (mountaineer || unit.HasSpa(PilotAbility.FootCavalry)))
                inches -= 2;
            if (mountaineer && Level(from, profile) != Level(to, profile)) inches -= 2;
            return true;
        }

        internal static Tile RoofSurface(Tile tile) => new("clear", tile.Elevation + tile.BuildingHeight);

        public static HexDirection SnapFacing(double x, double z, HexDirection previous, double deadZone)
        {
            if (x * x + z * z <= deadZone * deadZone) return previous;
            int sector = (int)Math.Floor(Math.Atan2(x, z) / (Math.PI / 3) + 0.5);
            return (HexDirection)((sector + 6) % 6);
        }
    }
}
