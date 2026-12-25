using System;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action showRiver, showOverpass, showStreets;
        private Action showStreetShowcase, showWaterShowcase, showUrbanShowcase;
        internal void ConfigureRazgriz(Action open) => ConfigureTerrainShowcase("Razgriz terrain showcase", open);
        internal void ConfigureStreets(Action open) => showStreets = open;
        internal void ConfigureShowcases(Action streets, Action water, Action urban) =>
            (showStreetShowcase, showWaterShowcase, showUrbanShowcase) = (streets, water, urban);
        internal void ConfigureBridges(Action river, Action overpass) => (showRiver, showOverpass) = (river, overpass);
    }
}
