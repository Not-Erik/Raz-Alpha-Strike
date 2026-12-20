using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class RazgrizTerrainCatalog : ScriptableObject
    {
        public const string ResourcePath = "Razgriz/TerrainCatalog";
        public const string VehiclePropsPath = "Razgriz/VehicleScenarioProps";
        private static RazgrizTerrainCatalog combined;

        [Serializable]
        public sealed class Entry
        {
            public string id, name, role, category, variantOf, prefabPath, baseTreatment;
            public int hexCount, nominalLevel;
            public bool damaged, canStackAbove, roofAccessoryCompatible;
            public bool nativeScale;
            public Offset[] cellOffsets;
            public float stackStepUnits, actualHeightUnits;
            public int[] portsDegreesCAD;
            public GameObject prefab;

            public bool RequiresCutout => baseTreatment == "depressed_surface_requires_terrain_cutout";
        }

        [Serializable]
        public struct Offset
        {
            public float x, z;
        }

        public int formatVersion;
        public float hexPitchUnits, levelHeightUnits;
        public Entry[] assets;

        private Dictionary<string, Entry> byId, damagedByIntact;

        private void OnValidate() => (byId, damagedByIntact) = (null, null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCatalog() => combined = null;

        internal static RazgrizTerrainCatalog Load()
        {
            if (combined != null) return combined;
            var terrain = Resources.Load<RazgrizTerrainCatalog>(ResourcePath);
            var props = Resources.Load<RazgrizTerrainCatalog>(VehiclePropsPath);
            if (terrain == null || props == null) return terrain != null ? terrain : props;
            combined = Instantiate(terrain);
            combined.assets = terrain.assets.Concat(props.assets).ToArray();
            return combined;
        }

        public Entry Find(string id)
        {
            Index();
            return id != null && byId.TryGetValue(id, out var entry) ? entry : null;
        }

        public Entry DamagedVersion(string id)
        {
            Index();
            return id != null && damagedByIntact.TryGetValue(id, out var entry) ? entry : null;
        }

        private void Index()
        {
            if (byId != null) return;
            byId = new Dictionary<string, Entry>(StringComparer.Ordinal);
            damagedByIntact = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var entry in assets)
            {
                byId.Add(entry.id, entry);
                if (entry.damaged && !string.IsNullOrEmpty(entry.variantOf))
                    damagedByIntact.TryAdd(entry.variantOf, entry);
            }
        }

        internal float HorizontalScale => 2 * StreetTiles.Apothem / hexPitchUnits;
        internal float VerticalScale => BattlefieldView.ElevationStep / levelHeightUnits;
        internal bool HasVegetation => Find(VegetationId("light-woods"))?.prefab != null;
        internal static Quaternion Rotation(int facing) => Quaternion.Euler(0, 30 + 60 * facing, 0);
        internal static Quaternion Rotation(Entry entry, int facing) =>
            entry.nativeScale ? Quaternion.Euler(0, 60 * facing, 0) : Rotation(facing);

        internal Vector3 Scale(Entry entry) =>
            entry.nativeScale ? Vector3.one : new Vector3(HorizontalScale, VerticalScale, HorizontalScale);

        internal static string VegetationId(string terrain, bool rounded = false) => terrain switch
        {
            "woods" or "light-woods" => rounded ? "nature__rounded_woods_light" : "nature__star_woods_light",
            "heavy-woods" => rounded ? "nature__rounded_woods_heavy" : "nature__dense_star_forest_l2",
            "ultra-woods" => rounded ? "nature__rounded_woods_ultra_heavy" : "nature__star_woods_ultra_heavy",
            "light-jungle" => "nature__jungle_light",
            "heavy-jungle" => "nature__jungle_heavy",
            "ultra-jungle" => "nature__jungle_ultra_heavy",
            _ => null
        };

        public static bool IsVegetationModel(string id) => id != null &&
            (id == "nature__dense_star_forest_l2" || id.StartsWith("nature__star_woods_", StringComparison.Ordinal) ||
            id.StartsWith("nature__rounded_woods_", StringComparison.Ordinal) || id.StartsWith("nature__jungle_", StringComparison.Ordinal));

        internal bool TryPlace(Entry entry, Hex anchor, int facing, out Vector3 pivot, out Hex[] footprint)
        {
            var (x, z) = anchor.ToPlane();
            pivot = default;
            footprint = null;
            if (entry?.cellOffsets == null || entry.hexCount <= 0 || entry.cellOffsets.Length != entry.hexCount) return false;
            var rotation = Rotation(entry, facing);
            // Unity's FBX import mirrors CAD X. The supplied offsets already convert CAD Y to Unity Z.
            Vector3 OffsetInGrid(Offset cell) =>
                rotation * (entry.nativeScale ? new Vector3(cell.x, 0, cell.z) :
                    new Vector3(-cell.x * HorizontalScale, 0, cell.z * HorizontalScale));
            pivot = new Vector3((float)x, 0, (float)z) - OffsetInGrid(entry.cellOffsets[0]);
            var cells = new Hex[entry.hexCount];
            for (int i = 0; i < cells.Length; i++)
            {
                var point = pivot + OffsetInGrid(entry.cellOffsets[i]);
                cells[i] = Hex.FromPlane(point.x, point.z);
                var (cellX, cellZ) = cells[i].ToPlane();
                if (Math.Abs(point.x - cellX) > 0.001 || Math.Abs(point.z - cellZ) > 0.001 ||
                    Array.IndexOf(cells, cells[i], 0, i) >= 0) return false;
            }
            footprint = cells;
            return true;
        }

        internal static int RoadPorts(Entry entry)
        {
            int mask = 0;
            if (entry?.portsDegreesCAD == null) return mask;
            foreach (int degrees in entry.portsDegreesCAD)
                if (degrees % 60 == 0) mask |= 1 << (((5 - degrees / 60) % 6 + 6) % 6);
            return mask;
        }

        internal static bool CanStack(Entry lower, Entry upper)
        {
            if (lower == null || upper == null || lower.damaged || upper.damaged ||
                lower.cellOffsets == null || upper.cellOffsets == null) return false;
            if (upper.role == "roof_accessory") return lower.roofAccessoryCompatible && upper.hexCount == 1;
            if (upper.role != "upper" || !lower.canStackAbove || lower.stackStepUnits <= 0 ||
                lower.cellOffsets.Length != upper.cellOffsets.Length) return false;
            for (int i = 0; i < lower.cellOffsets.Length; i++)
                if (Mathf.Abs(lower.cellOffsets[i].x - upper.cellOffsets[i].x) > 0.001f ||
                    Mathf.Abs(lower.cellOffsets[i].z - upper.cellOffsets[i].z) > 0.001f) return false;
            return true;
        }
    }
}
