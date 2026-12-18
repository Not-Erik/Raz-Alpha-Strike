using System;
using System.Globalization;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum TransportBay { Infantry, Mech, External }

    public readonly struct TransportCapacity
    {
        public decimal Infantry { get; }
        public decimal CargoTons { get; }
        public int Mechs { get; }
        public int MechDoors { get; }
        public decimal CargoRequirement { get; }

        internal TransportCapacity(UnitProfile profile, decimal convertedTons)
        {
            var infantry = Read(profile, "IT", out _);
            var cargo = Read(profile, "CT", out _);
            var mech = Read(profile, "MT", out int doors);
            if (convertedTons < 0 || convertedTons > cargo || convertedTons != 0 && profile.IsMech)
                throw new ArgumentOutOfRangeException(nameof(convertedTons), "Only a non-Mech can convert available CT to IT before battle.");
            CargoTons = cargo - convertedTons;
            Infantry = infantry + convertedTons / 2;
            MechDoors = doors;
            Mechs = doors > 0 ? (int)mech : 0;
            CargoRequirement = Read(profile, "CAR", out _);
        }

        private static decimal Read(UnitProfile profile, string prefix, out int doors)
        {
            doors = 0;
            if (profile == null) return 0;
            foreach (var ability in profile.Sua)
            {
                string code = ability.Code;
                if (code == null || !code.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var value = code.AsSpan(prefix.Length);
                int doorMarker = value.IndexOf('D');
                if (doorMarker > 0)
                {
                    int.TryParse(value[(doorMarker + 1)..], out doors);
                    value = value[..doorMarker];
                }
                if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number))
                    return Math.Max(0, number);
            }
            return 0;
        }
    }

    internal static class TransportRules
    {
        internal const int BoardingCost = 2;

        internal static bool Fits(UnitState carrier, UnitState passenger, TransportBay bay)
        {
            if (carrier == passenger || carrier.Team != passenger.Team || carrier.Airborne || passenger.Airborne ||
                carrier.Carrier != null || passenger.Carrier != null || passenger.BuildingPosition == BuildingPosition.Interior || passenger.Passengers.Count != 0 ||
                carrier.IsDestroyed) return false;
            var type = passenger.Definition.Profile;
            var capacity = carrier.Definition.Transport;
            return bay switch
            {
                TransportBay.Infantry => type?.IsInfantry == true && passenger.Definition.Transport.CargoRequirement > 0 &&
                    carrier.UsedInfantryCapacity + passenger.Definition.Transport.CargoRequirement <= capacity.Infantry,
                TransportBay.Mech => type?.IsMech == true && carrier.UsedMechCapacity < capacity.Mechs &&
                    carrier.MechDoorUses < 2L * capacity.MechDoors,
                TransportBay.External => type?.Kind == UnitKind.BattleArmor && carrier.ExternalPassenger == null &&
                    (carrier.Definition.Profile?.IsMech == true || carrier.Definition.Profile?.IsVehicle == true) &&
                    (type.HasAbility("XMEC") || type.HasAbility("MEC") && carrier.Definition.Profile.HasAbility("OMNI")),
                _ => false
            };
        }

        internal static bool Contact(BattlefieldMap map, UnitState carrier, UnitState passenger, Hex passengerHex, int passengerFloor = 0, int? passengerDeck = null)
        {
            if (!map.Contains(passengerHex) || carrier.Position.Distance(passengerHex) != 1) return false;
            var passengerTile = map[passengerHex];
            var carrierTile = map[carrier.Position];
            var profile = passenger.Definition.Profile;
            int passengerLevel = passengerDeck ?? (GroundMovement.Level(passengerTile, profile) + passengerFloor);
            bool occupiable = passengerDeck.HasValue || GroundMovement.CanOccupy(passengerTile, profile) ||
                passengerTile.Wall && passengerFloor > 0 && passengerFloor == passengerTile.BuildingHeight;
            return occupiable && map.HasBridgeClearance(passengerHex, passengerLevel, profile?.Height ?? 2, passengerDeck.HasValue) &&
                Math.Abs((long)passengerLevel - (carrier.BridgeDeckLevel ??
                    (GroundMovement.Level(carrierTile, carrier.Definition.Profile) + carrier.BuildingFloor))) <= 1;
        }

        internal static Hex? EmergencyExit(UnitRoster roster, UnitState carrier, UnitState passenger)
        {
            var map = roster.Map;
            var open = new List<Hex>(6);
            var costs = new Dictionary<Hex, int>();
            for (int side = 0; side < 6; side++)
            {
                var hex = carrier.Position.Neighbor((HexDirection)side);
                if (map.BuildingAt(hex) is { Collapsed: false } || !Contact(map, carrier, passenger, hex)) continue;
                if (!roster.TryGet(hex, out _)) return hex;
                open.Add(hex);
                costs.Add(hex, 0);
            }

            // A blocked adjacent landing extends to the nearest legal hex by movement cost.
            while (open.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                    if (costs[open[i]] < costs[open[best]]) best = i;
                var current = open[best];
                open.RemoveAt(best);
                if (!roster.TryGet(current, out _)) return current;
                for (int side = 0; side < 6; side++)
                {
                    var next = current.Neighbor((HexDirection)side);
                    if (!map.Contains(next) || next.Equals(carrier.Position) || map.BuildingAt(next) is { Collapsed: false } ||
                        !map.HasBridgeClearance(next, GroundMovement.Level(map[next], passenger.Definition.Profile), passenger.Definition.Profile?.Height ?? 2) ||
                        !GroundMovement.TryUnitCost(map[current], map[next], passenger, out int step)) continue;
                    int cost = costs[current] + step;
                    if (costs.TryGetValue(next, out int oldCost) && oldCost <= cost) continue;
                    if (!open.Contains(next)) open.Add(next);
                    costs[next] = cost;
                }
            }
            return null;
        }

        internal static bool CanDropFromAir(UnitState passenger) => passenger.JumpMove > 0 ||
            passenger.Definition.Profile?.HasAbility("PAR") == true;
    }
}
