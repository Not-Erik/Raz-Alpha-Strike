using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal enum EditorAssetTab { Terrain, Objects, System }
    internal enum EditorAssetKind { Ground, Road, Bridge, Fieldwork, Building, Wall, Prefab, System }

    internal sealed class MapEditorAsset
    {
        internal readonly string Id, Name, Family, Detail;
        internal readonly string SourceId;
        internal readonly EditorAssetTab Tab;
        internal readonly EditorAssetKind Kind;
        internal readonly RazgrizTerrainCatalog.Entry Prefab;
        internal readonly Color Color;
        internal readonly BuildingKind Profile;
        internal readonly bool RoundedWoods;

        internal MapEditorAsset(string id, string name, string family, string detail, EditorAssetTab tab,
            EditorAssetKind kind, Color color, RazgrizTerrainCatalog.Entry prefab = null, BuildingKind profile = BuildingKind.Light,
            string sourceId = null, bool roundedWoods = false)
        {
            Id = id; Name = name; Family = family; Detail = detail; Tab = tab; Kind = kind;
            Color = color; Prefab = prefab; Profile = profile; SourceId = sourceId ?? id; RoundedWoods = roundedWoods;
        }

        internal bool Upper => Prefab?.role is "upper" or "roof_accessory";
        internal int RoadMask => Kind == EditorAssetKind.Road && Prefab != null ? RazgrizTerrainCatalog.RoadPorts(Prefab) : 0;
        internal bool Matches(string query) =>
            Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            Family.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            Detail.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    internal sealed class MapEditorAssets
    {
        private readonly List<MapEditorAsset> assets = new();
        private readonly Dictionary<(EditorAssetTab Tab, string Family), string> selectedVariants = new();
        private readonly string[] selectedFamilies = new string[3];

        internal MapEditorAssets() { }

        internal void Replace(IEnumerable<MapEditorAsset> list)
        {
            assets.Clear();
            assets.AddRange(list);
        }

        internal MapEditorAssets(IEnumerable<(string Id, string Label, Color Color)> terrains, RazgrizTerrainCatalog catalog)
        {
            foreach (var (id, label, color) in terrains)
            {
                var standard = catalog?.HasVegetation == true ? catalog.Find(RazgrizTerrainCatalog.VegetationId(id)) : null;
                assets.Add(new MapEditorAsset(id, label, TerrainFamily(id), "Hex surface", EditorAssetTab.Terrain,
                    EditorAssetKind.Ground, color, standard));
                var rounded = standard == null ? null : catalog.Find(RazgrizTerrainCatalog.VegetationId(id, rounded: true));
                if (rounded?.prefab != null && rounded != standard)
                    assets.Add(new MapEditorAsset(RoundedId(id), label + " · Rounded", TerrainFamily(id),
                        "Rounded canopy", EditorAssetTab.Terrain, EditorAssetKind.Ground, color, rounded,
                        sourceId: id, roundedWoods: true));
            }
            assets.Add(Native("road", "Auto-connect road", "Roads", EditorAssetKind.Road, "Connects compatible neighbors"));
            assets.Add(Native("bridge", "Straight bridge", "Bridges", EditorAssetKind.Bridge, "Two banks · variable span"));
            assets.Add(Native("fieldwork", "Infantry fieldwork", "Trenches", EditorAssetKind.Fieldwork, "One hex"));
            assets.Add(Native("wall", "Fortified wall", "Walls", EditorAssetKind.Wall, "One hex", BuildingKind.Hardened));
            foreach (BuildingKind kind in Enum.GetValues(typeof(BuildingKind)))
                assets.Add(Native("building-" + kind, kind + " building", "Native buildings", EditorAssetKind.Building,
                    "One hex · adjustable height", kind));

            var installed = (catalog?.assets ?? Array.Empty<RazgrizTerrainCatalog.Entry>())
                .Where(entry => entry != null && entry.prefab != null && !string.IsNullOrWhiteSpace(entry.id))
                .GroupBy(entry => entry.id, StringComparer.Ordinal).Select(group => group.First()).ToArray();
            var byId = installed.ToDictionary(entry => entry.id, StringComparer.Ordinal);
            var seen = new HashSet<(GameObject, string)>();
            foreach (var entry in installed)
            {
                if (catalog.HasVegetation && RazgrizTerrainCatalog.IsVegetationModel(entry.id) ||
                    entry.role is not ("ground" or "trench" or "upper" or "roof_accessory" or "surface") ||
                    entry.hexCount <= 0 || entry.cellOffsets?.Length != entry.hexCount ||
                    !seen.Add((entry.prefab, entry.role))) continue;
                var kind = entry.role == "surface" ? EditorAssetKind.Road : EditorAssetKind.Prefab;
                if (kind == EditorAssetKind.Road && RazgrizTerrainCatalog.RoadPorts(entry) == 0) continue;
                string family = Family(entry, byId);
                string detail = entry.hexCount == 1 ? "1 hex" : $"{entry.hexCount} hexes";
                if (entry.damaged) detail += " · damaged";
                else if (entry.role == "upper") detail += " · upper storey";
                else if (entry.role == "roof_accessory") detail += " · roof accessory";
                assets.Add(new MapEditorAsset(entry.id, entry.name, family, detail, EditorAssetTab.Objects, kind, HudWidgets.Secondary, entry));
            }

            AddSetting("properties", "Map dimensions", "Map properties", "Board size and feature count");
            AddSetting("validation", "Connectivity", "Map properties", "Run map validation");
            AddSetting("levels", "Elevation and depth", "Overlays", "Toggle battlefield labels");
            AddSetting("frame", "Frame battlefield", "Editor settings", "Reset camera framing");
            AddSetting("brush", "Brush radius", "Editor settings", "Default brush extent");
            selectedFamilies[(int)EditorAssetTab.Terrain] = "Open ground";
            selectedFamilies[(int)EditorAssetTab.Objects] = "Townhouses";
            selectedFamilies[(int)EditorAssetTab.System] = "Map properties";
        }

        internal void ApplyDatabaseOverrides()
        {
            var original = assets.ToArray();
            var palette = original.Where(asset => asset.Tab != EditorAssetTab.System)
                .ToDictionary(asset => (asset.Tab, asset.Id));
            assets.Clear();
            foreach (var asset in original)
            {
                if (asset.Tab == EditorAssetTab.System) { assets.Add(asset); continue; }
                var kind = asset.Tab == EditorAssetTab.Terrain ? DatabaseOverrides.Kind.Terrain : DatabaseOverrides.Kind.Objects;
                if (SupplementalDatabase.Disabled(kind, asset.SourceId)) continue;
                var name = asset.RoundedWoods
                    ? SupplementalDatabase.DisplayName(kind, asset.SourceId, asset.Name.Replace(" · Rounded", "")) + " · Rounded"
                    : SupplementalDatabase.DisplayName(kind, asset.Id, asset.Name);
                assets.Add(Copy(asset, asset.Id, name, SupplementalDatabase.TerrainColor(asset.SourceId, asset.Color)));
            }
            var entries = DatabaseOverrides.Current?.Data.Entries ?? Array.Empty<DatabaseOverrides.Record>();
            foreach (var record in entries)
            {
                if (record.Disabled || !record.Id.StartsWith("custom:", StringComparison.Ordinal)) continue;
                var tab = record.Kind == DatabaseOverrides.Kind.Terrain ? EditorAssetTab.Terrain : EditorAssetTab.Objects;
                if (record.Kind is not (DatabaseOverrides.Kind.Terrain or DatabaseOverrides.Kind.Objects)) continue;
                var id = (string)record.Properties[tab == EditorAssetTab.Terrain ? "terrainId" : "assetId"];
                if (id == null || !palette.TryGetValue((tab, id), out var source) || SupplementalDatabase.Disabled(record.Kind, id)) continue;
                assets.Add(Copy(source, record.Id, (string)record.Properties["name"], SupplementalDatabase.TerrainColor(record.Id, source.Color)));
            }

            static MapEditorAsset Copy(MapEditorAsset source, string id, string name, Color color) =>
                new(id, name ?? source.Name, source.Family, source.Detail, source.Tab, source.Kind, color,
                    source.Prefab, source.Profile, source.SourceId, source.RoundedWoods);
        }

        internal static string RoundedId(string terrain) => terrain + "-rounded";

        private void AddSetting(string id, string name, string family, string details) =>
            assets.Add(new MapEditorAsset(id, name, family, details, EditorAssetTab.System, EditorAssetKind.System, HudWidgets.Title));

        internal MapEditorAsset Find(string id) => assets.Find(asset => asset.Id == id);
        internal IEnumerable<MapEditorAsset> For(EditorAssetTab tab) => assets.Where(asset => asset.Tab == tab);

        internal string FamilyFor(EditorAssetTab tab) => selectedFamilies[(int)tab];

        internal MapEditorAsset SelectFamily(EditorAssetTab tab, string family)
        {
            selectedFamilies[(int)tab] = family;
            var key = (tab, family);
            return assets.FirstOrDefault(asset => asset.Tab == tab && asset.Family == family &&
                selectedVariants.TryGetValue(key, out var id) && asset.Id == id) ??
                assets.FirstOrDefault(asset => asset.Tab == tab && asset.Family == family);
        }

        internal void Remember(MapEditorAsset asset)
        {
            selectedFamilies[(int)asset.Tab] = asset.Family;
            selectedVariants[(asset.Tab, asset.Family)] = asset.Id;
        }

        private static MapEditorAsset Native(string id, string name, string family, EditorAssetKind kind, string detail,
            BuildingKind profile = BuildingKind.Light) => new(id, name, family, detail,
                EditorAssetTab.Objects, kind, HudWidgets.Title, profile: profile);

        private static string Family(RazgrizTerrainCatalog.Entry entry, Dictionary<string, RazgrizTerrainCatalog.Entry> catalog)
        {
            if (!string.IsNullOrEmpty(entry.variantOf) && catalog.TryGetValue(entry.variantOf, out var intact)) entry = intact;
            if (entry.role == "trench") return "Trenches";
            if (entry.role == "surface") return "Roads";
            var category = (entry.category ?? "").Split('/').Last().Trim();
            string name = entry.name ?? "";
            if (category.Contains("Extensions") && name.IndexOf("Apartment", StringComparison.OrdinalIgnoreCase) >= 0) return "Apartments";
            if (name.IndexOf("Warehouse", StringComparison.OrdinalIgnoreCase) >= 0) return "Warehouses";
            if (name.IndexOf("Tower", StringComparison.OrdinalIgnoreCase) >= 0) return "Towers";
            if (name.IndexOf("Forest", StringComparison.OrdinalIgnoreCase) >= 0) return "Forests";
            if (entry.role == "roof_accessory") return "Roof accessories";
            return category.Length == 0 ? "Scenery" : category;
        }

        private static string TerrainFamily(string id)
        {
            if (id.Contains("woods") || id.Contains("jungle") || id == "planted-fields") return "Vegetation";
            return id switch
            {
                "water" or "mud" or "swamp" or "quicksand" => "Water and wetlands",
                "ice" or "thin-ice" or "snow" or "tundra" => "Snow and ice",
                "magma-crust" or "magma-liquid" => "Volcanic",
                "paved" or "rails" or "rubble" or "ultra-rubble" => "Built surfaces",
                "rough" or "ultra-rough" or "gravel" or "crater" => "Rock and rubble",
                _ => "Open ground"
            };
        }
    }
}
