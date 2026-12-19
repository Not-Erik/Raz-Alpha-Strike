using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public sealed partial class BattleTurn
    {
        private readonly Dictionary<Hex, int> terrainDamage = new();
        private readonly List<(UnitState Unit, Hex Point)> terrainClearing = new();

        public int TerrainFactorAt(Hex point)
        {
            var map = roster.Map;
            if (!AdvancedTerrainEnabled || !map.Contains(point) || map.HasStructureAt(point)) return 0;
            int rating = map[point].TerrainId switch
            {
                "clear" or "rough" or "paved" => 20,
                "snow" => 2,
                "gravel" or "sand" => 10,
                "ice" or "thin-ice" => 4,
                "light-jungle" => 6, "heavy-jungle" => 10, "ultra-jungle" => 13,
                "magma-crust" or "planted-fields" => 3,
                "tundra" => 7,
                "woods" or "light-woods" => 5, "heavy-woods" => 9, "ultra-woods" => 12,
                _ => 0
            };
            return System.Math.Max(0, rating - terrainDamage.GetValueOrDefault(point));
        }

        public bool CanClearWoods(UnitState unit) => IsCombatAttacker(unit) && Mission?.AllowsWeapons(unit) != false &&
            !unit.Airborne && !unit.OnBridgeDeck &&
            unit.Definition.Profile.HasAnyAbility("SAW", "ENG") && TerrainFactorAt(unit.Position) > 0 &&
            roster.Map[unit.Position].TerrainId is ("woods" or "light-woods" or "heavy-woods" or "ultra-woods");

        public bool DeclareWoodsClearance(UnitState unit)
        {
            if (!CanClearWoods(unit)) return false;
            declared.Add(unit);
            terrainClearing.Add((unit, unit.Position));
            Log($"{BattleDamage.Name(unit)} commits SAW/ENG woods clearance.", detail: "Replaces the unit attack. Three automatic TF damage without ignition.");
            return true;
        }

        private void ResolveTerrainClearing(Team side)
        {
            foreach (var order in terrainClearing)
                if (order.Unit.Team == side) DamageTerrain(order.Point, 3, "SAW/ENG");
            terrainClearing.RemoveAll(order => order.Unit.Team == side);
        }

        private bool DamageTerrain(Hex point, int damage, string source)
        {
            int before = TerrainFactorAt(point);
            if (before <= 0 || damage <= 0) return false;
            var map = roster.Map;
            var tile = map[point];
            int after = System.Math.Max(0, before - damage);
            Log($"{tile.TerrainId} {point.ToOffset()} TF {before} → {after}.",
                detail: $"{source}: {before} TF − {damage}, minimum 0. No unit damage from terrain conversion.");
            if (after > 0)
            {
                terrainDamage[point] = terrainDamage.GetValueOrDefault(point) + damage;
                return true;
            }
            terrainDamage.Remove(point);
            Tile replacement = tile.TerrainId switch
            {
                "clear" or "rough" or "sand" => new Tile("crater", tile.Elevation - 1),
                "snow" => new Tile("mud", tile.Elevation),
                "ice" => new Tile("clear", tile.Elevation),
                "thin-ice" => new Tile("water", tile.Elevation - tile.IceDepth, waterSurface: tile.Elevation),
                "magma-crust" => new Tile("magma-liquid", tile.Elevation),
                _ => new Tile("rough", tile.Elevation)
            };
            map.ChangeTerrain(point, replacement);
            if (roster.TryGet(point, out var occupant) && occupant != null && !occupant.Airborne && !occupant.OnBridgeDeck)
            {
                if (replacement.TerrainId == "water" && !GroundMovement.CanOccupy(replacement, occupant.Definition.Profile))
                    immediateStructuralDamage.QueueStructuralDestruction(occupant);
                else if (replacement.TerrainId == "magma-liquid") ApplyLiquidMagma(occupant, 0);
                UnitDrifted?.Invoke(occupant);
            }
            return false;
        }

        private bool TickTerrainFire(Hex point)
        {
            var map = roster.Map;
            if (map.BuildingAt(point) is { Collapsed: false }) return TickBuildingFire(point);
            // Open clear/rough ground has no fuel layer. Its profile remains available for excavation.
            var terrain = map[point].TerrainId;
            return (terrain is "woods" or "planted-fields" || AdvancedTerrain.Density(terrain) > 0) &&
                DamageTerrain(point, 2, "End-phase fire");
        }
    }
}
