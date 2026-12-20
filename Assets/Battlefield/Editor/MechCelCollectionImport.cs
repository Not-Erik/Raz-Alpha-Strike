using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class MechCelPilotImport
    {
        private const string CollectionEntryName = "CollectionEntry.json";
        private const string PreparedFile = "Prepared.json";

        [Serializable]
        private sealed class PreparedModel
        {
            public string chassis;
            public string sourceHash;
            public string model;
            public int textureSize;
        }

        [Serializable] private sealed class VehicleManifest
        {
            [Serializable] internal sealed class Entry
            {
                public string key, motive;
                public float spanMm;
                public int objectHexes;
            }
            public Entry[] entries;
        }

        [MenuItem("Tools/AlphaStrike/Import prepared painting collection")]
        private static void ImportCollectionFromPicker()
        {
            string source = EditorUtility.OpenFolderPanel("Select prepared painting collection", "", "");
            if (!string.IsNullOrEmpty(source)) ImportCollection(source);
        }

        public static void PrepareCollectionBatch()
        {
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-mechCollectionPath");
            if (option < 0 || option + 1 >= args.Length)
                throw new ArgumentException("Supply -mechCollectionPath with the prepared collection folder.");
            ImportCollection(args[option + 1]);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) CreatePreviewScene();
        }

        public static void ImportCollection(string source)
        {
            string metadataPath = Path.Combine(source, "VehicleModels.json");
            var vehicle = File.Exists(metadataPath) ? JsonUtility.FromJson<VehicleManifest>(File.ReadAllText(metadataPath))
                .entries.ToDictionary(entry => entry.key, StringComparer.Ordinal) : null;
            var candidates = Directory.EnumerateDirectories(source)
                .Where(directory => vehicle == null || vehicle.ContainsKey(Path.GetFileName(directory)))
                .Select(directory => Path.Combine(directory, PreparedFile)).Where(File.Exists)
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
            if (candidates.Length == 0) throw new InvalidDataException("No completed collection assets.");
            if (vehicle != null && candidates.Length != vehicle.Count)
                throw new InvalidDataException("Vehicle manifest references an unfinished model.");

            var entries = new List<(string Model, string Entry)>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string manifest in candidates)
                {
                    string directory = Path.GetDirectoryName(manifest);
                    string key = Path.GetFileName(directory);
                    var prepared = JsonUtility.FromJson<PreparedModel>(File.ReadAllText(manifest));
                    if (prepared == null || string.IsNullOrEmpty(prepared.model) ||
                        Path.GetFileName(prepared.model) != prepared.model ||
                        !prepared.model.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrEmpty(prepared.sourceHash) || prepared.sourceHash.Length != 64)
                        throw new InvalidDataException($"Invalid preparation manifest: {manifest}");
                    string relativeFolder = $"Collection/{key}";
                    string destination = ImportRoot + relativeFolder;
                    Directory.CreateDirectory(destination);
                    foreach (string filename in TextureNames.Prepend(prepared.model))
                        CopyAsset(Path.Combine(directory, filename), Path.Combine(destination, filename));
                    var entry = new MechPaintCatalog.Entry
                    {
                        chassis = string.IsNullOrWhiteSpace(prepared.chassis) ? key : prepared.chassis,
                        chassisId = key,
                        textureSize = prepared.textureSize == 0 ? 512 : prepared.textureSize,
                        assetId = $"painting-collection/{prepared.sourceHash}:{Digest(Path.Combine(destination, prepared.model))}",
                        modelPath = $"{MechCelPreview.ResourceRoot}/{relativeFolder}/{Path.GetFileNameWithoutExtension(prepared.model)}"
                    };
                    if (vehicle?.TryGetValue(key, out var visual) == true)
                    {
                        entry.spanMm = visual.spanMm;
                        entry.motive = visual.motive;
                        entry.objectHexes = visual.objectHexes;
                    }
                    string metadata = $"{destination}/{CollectionEntryName}";
                    string json = JsonUtility.ToJson(entry, true);
                    if (!File.Exists(metadata) || File.ReadAllText(metadata) != json) File.WriteAllText(metadata, json);
                    entries.Add(($"{destination}/{prepared.model}", metadata));
                }
                if (vehicle != null)
                    CopyAsset(Path.Combine(source, "VehicleMappings.json"), ImportRoot + "VehicleMappings.json");
            }
            finally { AssetDatabase.StopAssetEditing(); }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            int valid = 0;
            foreach (var (model, entry) in entries)
            {
                if (IsCollectionModel(model, out string error)) valid++;
                else Debug.LogError($"Collection import {model}: {error}");
            }
            RefreshCatalog();
            if (vehicle != null)
                VehicleScenarioPropsImport.Register(entries.Select(row =>
                    JsonUtility.FromJson<MechPaintCatalog.Entry>(File.ReadAllText(row.Entry))));
            Debug.Log($"Painting collection import: {valid}/{entries.Count} complete assets validated.");
            if (valid != entries.Count) throw new InvalidDataException("Some imported painting assets failed Unity validation.");
        }

        private static bool IsCollectionModel(string path, out string error)
        {
            error = "expected three native LOD renderers, readable UV0 geometry and valid transforms";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount != 3) return false;
            var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                if (levels[i].renderers.Length != 1) return false;
                var renderer = levels[i].renderers[0];
                if (!renderer.name.EndsWith($"_LOD{i}", StringComparison.Ordinal) ||
                    !renderer.TryGetComponent<MeshFilter>(out var filter)) return false;
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || mesh.GetIndexCount(0) == 0 ||
                    !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0) ||
                    mesh.bounds.size.sqrMagnitude <= 0) return false;
            }
            var metadata = path[..(path.LastIndexOf('/') + 1)] + CollectionEntryName;
            var entry = JsonUtility.FromJson<MechPaintCatalog.Entry>(File.ReadAllText(metadata));
            int size = entry.textureSize == 0 ? 512 : entry.textureSize;
            if (size != 512 && size != 1024 && size != 2048)
            {
                error = "unsupported texture size";
                return false;
            }
            foreach (string name in TextureNames)
            {
                string texturePath = path[..(path.LastIndexOf('/') + 1)] + name;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                bool paint = name == "Paint.png";
                bool ids = name == "Region_ID.png";
                if (texture == null || texture.width != size || texture.height != size || texture.mipmapCount != 1 ||
                    texture.wrapMode != TextureWrapMode.Clamp || texture.isDataSRGB != paint ||
                    texture.filterMode != (ids ? FilterMode.Point : FilterMode.Bilinear) ||
                    (ids && texture.format != TextureFormat.RGBA32))
                {
                    error = $"unexpected texture settings in {texturePath}";
                    return false;
                }
            }
            error = null;
            return true;
        }

        private static string Digest(string path)
        {
            using var sha = SHA256.Create();
            using var file = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }

        private static void CopyAsset(string from, string to)
        {
            if (!File.Exists(to) || new FileInfo(from).Length != new FileInfo(to).Length || Digest(from) != Digest(to))
                File.Copy(from, to, true);
        }
    }
}
