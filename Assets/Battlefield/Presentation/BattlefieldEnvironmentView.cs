using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattlefieldView
    {
        private bool nextEnvironmentEnabled = true, nextFireEnabled = true;
        private BattlefieldMap environmentMap;
        private int environmentRevision;
        private string environmentReadout;

        private void ConfigureEnvironment() => hud.ConfigureEnvironment(() => nextEnvironmentEnabled,
            () => nextEnvironmentEnabled = !nextEnvironmentEnabled,
            () => nextFireEnabled, () => nextFireEnabled = !nextFireEnabled,
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.Storm),
            () => ShowMap(MapSize.Standard, 0, scenario: BattlefieldFixture.LowGravity), () =>
            {
                if (units.Turn.SwitchSearchlight(units.Selected?.State)) RefreshEnvironment();
            });

        private BattlefieldMap EnvironmentalFixture(BattlefieldFixture scenario)
        {
            var source = BattlefieldMap.CreateGroundFixture();
            var conditions = scenario == BattlefieldFixture.Storm
                ? new BattlefieldEnvironment(nextEnvironmentEnabled, BattlefieldLight.Night, BattlefieldWeather.Rain,
                    BattlefieldTemperature.Cold, wind: 4, windDirection: HexDirection.NorthEast)
                : new BattlefieldEnvironment(nextEnvironmentEnabled, BattlefieldLight.Dusk, BattlefieldWeather.Fog,
                    BattlefieldTemperature.Hot, 0.7m, 1, HexDirection.SouthEast, atmosphere: BattlefieldAtmosphere.Thin, fireRules: nextFireEnabled);
            if (scenario == BattlefieldFixture.Storm)
            {
                conditions.AddZone(Hex.FromOffset(8, 5), EnvironmentalHex.CorrosivePool);
                conditions.AddZone(Hex.FromOffset(8, 6), EnvironmentalHex.CorrosivePool);
                conditions.AddZone(Hex.FromOffset(7, 7), EnvironmentalHex.Emi);
            }
            else
            {
                if (nextFireEnabled)
                {
                    conditions.AddZone(Hex.FromOffset(5, 8), EnvironmentalHex.Fire | EnvironmentalHex.LightSmoke);
                    conditions.AddZone(Hex.FromOffset(6, 8), EnvironmentalHex.HeavySmoke);
                }
                conditions.AddZone(Hex.FromOffset(7, 7), EnvironmentalHex.Emi);
            }
            return BattlefieldMap.Create(MapSize.Standard, hex =>
            {
                var (column, row) = hex.ToOffset();
                return nextEnvironmentEnabled && scenario == BattlefieldFixture.Storm && column == 6 && row is >= 4 and <= 6
                    ? new Tile("ice", source[hex].WaterSurface) : source[hex];
            }, conditions);
        }

        private void RefreshEnvironment()
        {
            if (map == null) return;
            RefreshVegetationOccupancy();
            var conditions = map.Environment;
            int revision = conditions?.Revision ?? -1;
            if (environmentMap != map || environmentRevision != revision)
            {
                environmentMap = map;
                environmentRevision = revision;
                movement.DrawEnvironment(map);
                environmentReadout = conditions is { Enabled: true, IsNormal: false }
                    ? $"{conditions.Light} · {WeatherLabel(conditions.Weather)} · {conditions.Temperature}\n" +
                      $"{conditions.Gravity:0.##} G · {conditions.Atmosphere} air\nWind {conditions.Wind}" +
                      (conditions.WindDirection is { } wind ? $" {wind}" : "") +
                      (conditions.GlobalEmi ? " · EMI" : "")
                    : null;
                if (previousHover.HasValue || selected.HasValue) hud.Inspect(Describe(previousHover), Describe(selected));
            }
            var selectedUnit = units.Selected?.State;
            hud.ShowEnvironment(environmentReadout, units.Turn.CanSwitchSearchlight(selectedUnit), selectedUnit?.Searchlight == true);
        }

        private static string WeatherLabel(BattlefieldWeather weather) => weather switch
        {
            BattlefieldWeather.Fog => "Heavy fog",
            BattlefieldWeather.Sand => "Blowing sand",
            BattlefieldWeather.Downpour => "Torrential rain",
            _ => weather.ToString()
        };

        private string DescribeEnvironment(Hex hex)
        {
            var zones = map.Environment?.At(hex) ?? EnvironmentalHex.None;
            string note = map.IsIlluminated(hex) ? " · Illuminated" : "";
            if ((zones & EnvironmentalHex.CorrosivePool) != 0) note += " · Corrosive pool";
            if ((zones & EnvironmentalHex.Emi) != 0) note += " · EMI";
            if ((zones & EnvironmentalHex.Fire) != 0) note += " · Fire";
            if ((zones & EnvironmentalHex.HeavySmoke) != 0) note += " · Heavy smoke";
            else if ((zones & EnvironmentalHex.LightSmoke) != 0) note += " · Light smoke";
            return note;
        }
    }
}
