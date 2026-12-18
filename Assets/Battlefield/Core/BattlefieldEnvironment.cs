using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum BattlefieldLight { Daylight, Dusk, Night, Moonless, PitchBlack }
    public enum BattlefieldWeather { Clear, Fog, Sand, Rain, Downpour, Snow, Sleet, Blizzard }
    public enum BattlefieldTemperature { Normal, Cold, Hot }
    public enum BattlefieldAtmosphere { Standard, Thin, Thick, VeryThick }

    [Flags]
    public enum EnvironmentalHex { None = 0, CorrosivePool = 1, Emi = 2, Fire = 4, LightSmoke = 8, HeavySmoke = 16 }

    public sealed class BattlefieldEnvironment
    {
        private readonly Dictionary<Hex, EnvironmentalHex> zones = new();
        private readonly Dictionary<Hex, (int Started, bool Inferno)> fires = new();
        private readonly Dictionary<Hex, (int Turns, bool Heavy)> smoke = new();
        private readonly List<Hex> buffer = new();
        public bool Enabled { get; }
        public BattlefieldLight Light { get; }
        public BattlefieldWeather Weather { get; }
        public BattlefieldTemperature Temperature { get; }
        public BattlefieldAtmosphere Atmosphere { get; }
        public decimal Gravity { get; }
        public int Wind { get; }
        public HexDirection? WindDirection { get; }
        public bool GlobalEmi { get; }
        public bool FireRules { get; }
        public int Revision { get; private set; }
        public bool IsNormal => Light == BattlefieldLight.Daylight && Weather == BattlefieldWeather.Clear &&
            Temperature == BattlefieldTemperature.Normal && Atmosphere == BattlefieldAtmosphere.Standard &&
            Gravity == 1 && Wind == 0 && !WindDirection.HasValue && !GlobalEmi && zones.Count == 0 && fires.Count == 0 && smoke.Count == 0;

        public BattlefieldEnvironment(bool enabled = true, BattlefieldLight light = BattlefieldLight.Daylight,
            BattlefieldWeather weather = BattlefieldWeather.Clear, BattlefieldTemperature temperature = BattlefieldTemperature.Normal,
            decimal gravity = 1, int wind = 0, HexDirection? windDirection = null, bool globalEmi = false,
            BattlefieldAtmosphere atmosphere = BattlefieldAtmosphere.Standard, bool fireRules = false)
        {
            if (gravity <= 0 || wind is < 0 or > 4 || wind > 0 && !windDirection.HasValue)
                throw new ArgumentOutOfRangeException(nameof(gravity), "Use positive gravity and an explicit direction for winds above force zero.");
            Enabled = enabled;
            Light = light;
            Weather = weather;
            Temperature = temperature;
            Gravity = gravity;
            Wind = wind;
            WindDirection = windDirection;
            GlobalEmi = globalEmi;
            Atmosphere = atmosphere;
            FireRules = fireRules;
        }

        public void AddZone(Hex hex, EnvironmentalHex zone)
        {
            if (!Enabled) return;
            var persistent = zone & (EnvironmentalHex.Emi | EnvironmentalHex.CorrosivePool);
            if (persistent != 0) zones[hex] = zones.GetValueOrDefault(hex) | persistent;
            if ((zone & EnvironmentalHex.Fire) != 0) Ignite(hex, 0, false);
            if ((zone & (EnvironmentalHex.LightSmoke | EnvironmentalHex.HeavySmoke)) != 0)
                smoke[hex] = (2, (zone & EnvironmentalHex.HeavySmoke) != 0);
            Revision++;
        }

        public EnvironmentalHex At(Hex hex)
        {
            if (!Enabled) return EnvironmentalHex.None;
            var flags = zones.GetValueOrDefault(hex);
            if (fires.ContainsKey(hex)) flags |= EnvironmentalHex.Fire;
            if (smoke.TryGetValue(hex, out var cloud)) flags |= cloud.Heavy ? EnvironmentalHex.HeavySmoke : EnvironmentalHex.LightSmoke;
            return flags;
        }

        internal bool EmiAt(Hex hex) => Enabled && (GlobalEmi || (At(hex) & EnvironmentalHex.Emi) != 0);
        internal void RefreshLighting() => Revision++;
        internal int SmokeAt(Hex hex) => (At(hex) & EnvironmentalHex.HeavySmoke) != 0 ? 2 :
            (At(hex) & EnvironmentalHex.LightSmoke) != 0 ? 1 : 0;
        internal bool Sheltered(UnitState unit, Tile tile) => tile.BuildingHeight > 0 && unit.BuildingPosition != BuildingPosition.Roof ||
            unit.WaterDepthOn(tile) >= (unit.Definition.Profile?.Height ?? 2);

        internal bool WindUnderMinimum(UnitState unit) => Enabled && !unit.EnvironmentSheltered &&
            WindLoss(unit, false) > 0 && AdjustMove(unit, unit.NormalGroundMove, false, minimumWind: false) == 0;

        private int WindLoss(UnitState unit, bool jump)
        {
            var profile = unit.Definition.Profile;
            if (unit.EnvironmentSheltered || profile?.IsInfantry != true) return 0;
            if (profile.Kind == UnitKind.BattleArmor) return Wind >= 3 ? 2 : 0;
            if (Wind == 3) return 4;
            return Wind == 2 && (jump || profile.Motive == GroundMotive.Foot) ||
                Wind == 1 && !jump && profile.Motive == GroundMotive.Foot ? 2 : 0;
        }

        internal int AdjustMove(UnitState unit, int inches, bool jump, bool minimumWind = true, bool applyGravity = true)
        {
            if (!Enabled || inches <= 0) return inches;
            var profile = unit.Definition.Profile;
            if (Wind == 4 && !unit.EnvironmentSheltered && profile?.Kind == UnitKind.ConventionalInfantry)
                return jump ? 0 : 2;
            const int movementLimit = int.MaxValue / 2;
            int adjusted = !applyGravity || Gravity == 1 ? inches : Gravity < (decimal)inches / movementLimit ? movementLimit :
                Math.Max(1, (int)decimal.Round(inches / Gravity, 0, MidpointRounding.AwayFromZero));
            if (!jump && profile?.Motive is GroundMotive.Hover or GroundMotive.Vtol)
                adjusted += Atmosphere == BattlefieldAtmosphere.Thin ? -4 : Atmosphere == BattlefieldAtmosphere.Thick ? 2 : 0;
            if (Temperature == BattlefieldTemperature.Hot && !unit.Airborne &&
                profile is { IsInfantry: false, TracksHeat: false }) adjusted -= 2;
            int loss = WindLoss(unit, jump);
            adjusted -= loss;
            if (minimumWind && !jump && adjusted <= 0 && loss > 0) return 2;
            return Math.Max(0, adjusted);
        }

        internal bool CanAttack(UnitState unit) => !Enabled ||
            (!unit.WindMoveOnly || unit.StationaryThisTurn) &&
            (Wind != 4 || unit.Definition.Profile?.Kind != UnitKind.ConventionalInfantry || unit.EnvironmentSheltered);

        internal int AttackModifier(BattlefieldMap map, UnitState attacker, Hex origin, Hex target, bool weapon) =>
            AttackModifiers(map, attacker, origin, target, weapon).Total;

        internal EnvironmentAttackFactors AttackModifiers(BattlefieldMap map, UnitState attacker, Hex origin, Hex target, bool weapon)
        {
            if (!Enabled) return default;
            int weather = Weather switch
            {
                BattlefieldWeather.Downpour or BattlefieldWeather.Blizzard or BattlefieldWeather.Sand => 2,
                BattlefieldWeather.Clear => 0,
                _ => 1
            };
            int wind = Sheltered(attacker, map[origin]) ? 0 : Math.Max(0, Wind - 2);
            int darkness = Light != BattlefieldLight.Daylight && attacker.Definition.Profile?.Kind != UnitKind.BattleMech &&
                attacker.Definition.Profile?.HasAbility("SRCH") != true && !map.IsIlluminated(target) ? (int)Light : 0;
            int emi = weapon && attacker.Definition.Profile?.Kind != UnitKind.ConventionalInfantry &&
                (GlobalEmi || zones.Count > 0 && CombatGeometry.AnyOnLine(map, origin, target, EmiAt)) ? 2 : 0;
            return new EnvironmentAttackFactors(Weather, weather, Wind, wind, Light, darkness, emi);
        }

        internal bool Ignite(Hex hex, int turn, bool inferno) => fires.TryAdd(hex, (turn, inferno));

        internal bool Extinguish(Hex hex)
        {
            if (!fires.Remove(hex)) return false;
            Revision++;
            return true;
        }

        internal void AttackTerrain(BattlefieldMap map, Hex hex, int turn, Func<int> die, Action<string, string> log,
            bool intentional = false, bool inferno = false, int modifier = 0, string modifierSource = "attack")
        {
            if (!Enabled || !map.Contains(hex) || fires.ContainsKey(hex)) return;
            var tile = map[hex];
            if (tile.BuildingHeight > 0 && map.BuildingAt(hex) == null) return;
            int number = tile.BuildingHeight > 0 ? intentional ? 9 : 10 : tile.TerrainId switch
            {
                "clear" => 11, "rough" => 12, "woods" or "light-woods" or "heavy-woods" or "ultra-woods" or
                    "light-jungle" or "heavy-jungle" or "ultra-jungle" => intentional ? 6 : 9, _ => 0
            };
            if (inferno || number > 0)
            {
                int basis = number, temp = Temperature == BattlefieldTemperature.Hot ? -2 : Temperature == BattlefieldTemperature.Cold ? 1 : 0;
                int air = Atmosphere == BattlefieldAtmosphere.Thin ? 3 : Atmosphere == BattlefieldAtmosphere.Thick ? -2 :
                    Atmosphere == BattlefieldAtmosphere.VeryThick ? -4 : 0;
                int wind = Wind == 4 ? 4 : Math.Max(0, Wind - 1);
                int weather = Weather is BattlefieldWeather.Downpour or BattlefieldWeather.Blizzard ? 2 :
                    Weather is BattlefieldWeather.Rain or BattlefieldWeather.Snow or BattlefieldWeather.Sleet ? 1 : 0;
                number += modifier + temp + air + wind + weather;
                int a = inferno ? 0 : die(), b = inferno ? 0 : die();
                bool lit = (inferno || a + b >= number) && Ignite(hex, turn, inferno);
                string fuel = tile.BuildingHeight > 0 ? "building" : tile.TerrainId;
                log($"Fire {hex.ToOffset()}: " + (inferno ? "Inferno auto-ignition" : $"{a}+{b} vs TN {number}") + (lit ? " · ignited." : " · no ignition."),
                    inferno ? "Inferno ignition is automatic; no fire-starting dice consumed." :
                        $"Fire TN: {fuel} {basis}, {Temperature} {temp:+0;-0;0}, {Atmosphere} air {air:+0;-0;0}, " +
                        $"wind {wind:+0;-0;0}, {Weather} {weather:+0;-0;0}, {modifierSource} {modifier:+0;-0;0} = {number}. Roll total {a + b}.");
                if (lit) Revision++;
            }
        }

        internal void AdvanceFire(BattlefieldMap map, int turn, Func<int> die, Action<string, string> log,
            Func<Hex, bool> tickStructure = null)
        {
            if (!Enabled || fires.Count == 0 && smoke.Count == 0) return;
            buffer.Clear();
            buffer.AddRange(smoke.Keys);
            foreach (var hex in buffer)
            {
                var cloud = smoke[hex];
                bool heavy = cloud.Heavy;
                if (!fires.ContainsKey(hex))
                {
                    int a = die(), b = die(), wind = Wind == 4 ? 5 : Math.Max(0, Wind - 1);
                    bool dissipated = a + b + wind >= 10;
                    log($"Smoke {hex.ToOffset()}: {a}+{b} + wind {wind} vs TN 10" +
                        (dissipated ? heavy ? " · thinned." : " · dispersed." : " · persists."),
                        $"Dissipation check: {a}+{b}+{wind} = {a + b + wind}, {(dissipated ? "passed" : "failed")}.");
                    if (dissipated && !heavy) { smoke.Remove(hex); continue; }
                    if (dissipated) heavy = false;
                }
                if (cloud.Turns <= 1) smoke.Remove(hex);
                else smoke[hex] = (cloud.Turns - 1, heavy);
            }
            buffer.Clear();
            buffer.AddRange(fires.Keys);
            foreach (var hex in buffer)
            {
                var fire = fires[hex];
                if (fire.Started >= turn) continue;
                if (WindDirection is { } direction)
                {
                    for (int offset = -1; offset <= 1; offset++)
                    {
                        var adjoining = hex.Neighbor((HexDirection)(((int)direction + offset + 6) % 6));
                        if (map.Contains(adjoining))
                            AttackTerrain(map, adjoining, turn, die, log, intentional: true, modifier: 1, modifierSource: "downwind spread");
                    }
                    for (int reach = 1; reach <= Math.Min(3, Wind); reach++)
                    {
                        var drift = SupportRules.Offset(hex, direction, reach);
                        if (map.Contains(drift)) AddSmoke(drift, HeavyFireSmoke(map, hex, fire.Inferno));
                    }
                }
            }
            foreach (var fire in fires) AddSmoke(fire.Key, HeavyFireSmoke(map, fire.Key, fire.Value.Inferno));
            buffer.Clear();
            buffer.AddRange(fires.Keys);
            foreach (var hex in buffer)
            {
                string terrain = map[hex].TerrainId;
                bool hasFuel = map.BuildingAt(hex) != null || map.HasRule(OptionalBattleRules.AdvancedTerrain) &&
                    (terrain is "woods" or "planted-fields" || AdvancedTerrain.Density(terrain) > 0);
                bool survives = hasFuel && tickStructure != null ? tickStructure(hex) : fires[hex].Started >= turn;
                if (!survives)
                {
                    fires.Remove(hex);
                    log($"Fire {hex.ToOffset()} burned out.", "Fuel duration exhausted; smoke tracked separately.");
                }
            }
            Revision++;
        }

        private void AddSmoke(Hex hex, bool heavy) => smoke[hex] = (2, heavy || smoke.GetValueOrDefault(hex).Heavy);

        private static bool HeavyFireSmoke(BattlefieldMap map, Hex hex, bool inferno) =>
            inferno || map.BuildingAt(hex) is { Collapsed: false, Kind: >= BuildingKind.Heavy };
    }
}
