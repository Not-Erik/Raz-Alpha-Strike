namespace AlphaStrike.Battlefield
{
    internal static class AdvancedTerrain
    {
        internal static int Density(string terrain) => terrain switch
        {
            "light-woods" or "light-jungle" => 1,
            "heavy-woods" or "heavy-jungle" => 2,
            "ultra-woods" or "ultra-jungle" => 3,
            _ => 0
        };

        internal static string BasicTerrain(string terrain) => Density(terrain) > 0 ? "woods" : terrain switch
        {
            "mud" or "swamp" or "quicksand" or "tundra" or "snow" or "sand" or "magma-crust" or "magma-liquid" => "clear",
            "thin-ice" => "ice",
            "gravel" or "rails" => "rough",
            "ultra-rough" => "rough",
            _ => terrain
        };

        internal static bool Jungle(string terrain) => terrain.EndsWith("-jungle", System.StringComparison.Ordinal);
    }
}
