using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed partial class MechCelPilotImport : AssetPostprocessor
    {
        public const string ScenePath = "Assets/Scenes/MechCelPreview.unity";
        private const string ImportRoot = "Assets/PrivateUnitAssets/Resources/" + MechCelPreview.ResourceRoot + "/";
        private static readonly string[] TextureNames = { "AO.png", "Paint.png", "Region_ID.png" };
        private const string CatalogPath = ImportRoot + MechPaintCatalog.FileName + ".json";

        [MenuItem("Tools/AlphaStrike/Import five painting pilot chassis")]
        private static void ImportFromPicker()
        {
            string source = EditorUtility.OpenFolderPanel("Select Painting_Pilot", "", "");
            if (!string.IsNullOrEmpty(source)) Import(source);
        }

        [MenuItem("Tools/AlphaStrike/Open BattleMech cel preview")]
        private static void OpenPreview()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            RefreshCatalog();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                EditorSceneManager.OpenScene(ScenePath);
            else
                CreatePreviewScene();
        }

        public static void PrepareBatch()
        {
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-mechPilotPath");
            if (option < 0 || option + 1 >= args.Length)
                throw new ArgumentException("Supply -mechPilotPath with the local Painting_Pilot folder.");
            Import(args[option + 1]);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) CreatePreviewScene();
        }

        public static void Import(string source)
        {
            var files = new List<(string Source, string Target)>();
            foreach (var (chassis, model) in MechCelPreview.Pilot)
            {
                Add($"{model}.fbx");
                foreach (string filename in TextureNames) Add(filename);

                void Add(string filename)
                {
                    string path = Path.Combine(source, chassis, filename);
                    if (!File.Exists(path)) throw new FileNotFoundException($"Missing pilot asset for {chassis}.", path);
                    files.Add((path, $"{ImportRoot}{chassis}/{filename}"));
                }
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var (path, target) in files)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(path, target, true);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (var (chassis, model) in MechCelPreview.Pilot)
            {
                string path = $"{ImportRoot}{chassis}/{model}.fbx";
                string manifest = $"{ImportRoot}{chassis}/PaintAssetId.txt";
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                {
                    string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                    File.WriteAllText(manifest, $"painting-pilot/{model.ToLowerInvariant()}:{digest}");
                }
                AssetDatabase.ImportAsset(manifest, ImportAssetOptions.ForceSynchronousImport);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || !prefab.TryGetComponent<LODGroup>(out var lod) || lod.lodCount != 3)
                    throw new InvalidDataException($"Expected three native Unity LODs in {path}.");
                var levels = lod.GetLODs();
                for (int i = 0; i < levels.Length; i++)
                    if (levels[i].renderers.Length != 1 || !levels[i].renderers[0].name.EndsWith($"_LOD{i}", StringComparison.Ordinal))
                        throw new InvalidDataException($"Unexpected renderer assignment in {path}, LOD {i}.");
            }
            Debug.Log($"Imported {MechCelPreview.Pilot.Count} local painting pilot chassis.");
            RefreshCatalog();
        }

        public static void RefreshCatalog()
        {
            string directory = ImportRoot.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(directory)) return;
            var models = AssetDatabase.FindAssets("t:Model", new[] { directory })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .Where(path => AssetDatabase.LoadAssetAtPath<GameObject>(path)?.GetComponent<LODGroup>()?.lodCount == 3)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
            var folders = models.GroupBy(DirectoryOf).ToDictionary(group => group.Key, group => group.Count());
            using var sha = SHA256.Create();
            var entries = models.Select(path =>
            {
                string folder = DirectoryOf(path);
                if (path.StartsWith(ImportRoot + "Collection/", StringComparison.Ordinal))
                {
                    string metadata = $"{folder}/{CollectionEntryName}";
                    return File.Exists(metadata) && IsCollectionModel(path, out _) ?
                        JsonUtility.FromJson<MechPaintCatalog.Entry>(File.ReadAllText(metadata)) : null;
                }
                string model = Path.GetFileNameWithoutExtension(path);
                string chassis = Path.GetFileName(folder);
                bool variant = folder == directory || folders[folder] > 1;
                if (variant) chassis = folder == directory ? model : $"{chassis} ({model})";
                using var stream = File.OpenRead(path);
                string digest = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                return new MechPaintCatalog.Entry
                {
                    chassis = chassis,
                    chassisId = (variant ? chassis.Replace(" (", "-").Replace(")", "") : chassis).ToLowerInvariant().Replace(' ', '-'),
                    modelPath = $"{MechCelPreview.ResourceRoot}/{path[ImportRoot.Length..^4]}",
                    assetId = $"painting-pilot/{model.ToLowerInvariant()}:{digest}"
                };
            }).Where(entry => entry != null).ToArray();
            string json = JsonUtility.ToJson(new MechPaintCatalog { entries = entries }, true);
            if (File.Exists(CatalogPath) && File.ReadAllText(CatalogPath) == json) return;
            File.WriteAllText(CatalogPath, json);
            AssetDatabase.ImportAsset(CatalogPath, ImportAssetOptions.ForceSynchronousImport);

            static string DirectoryOf(string path) => path[..path.LastIndexOf('/')];
        }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(path =>
                path.StartsWith(ImportRoot, StringComparison.Ordinal) &&
                path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))) return;
            EditorApplication.delayCall -= RefreshCatalog;
            EditorApplication.delayCall += RefreshCatalog;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ImportRoot, StringComparison.Ordinal)) return;
            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.useFileUnits = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ImportRoot, StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            string name = Path.GetFileName(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.maxTextureSize = assetPath.StartsWith(ImportRoot + "Collection/", StringComparison.Ordinal) ? 2048 : 512;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.sRGBTexture = name == "Paint.png";
            importer.alphaSource = name == "Paint.png"
                ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false;
            importer.filterMode = name == "Region_ID.png" ? FilterMode.Point : FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (name == "Region_ID.png")
            {
                var settings = importer.GetDefaultPlatformTextureSettings();
                settings.format = TextureImporterFormat.RGBA32;
                importer.SetPlatformTextureSettings(settings);
            }
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(ImportRoot, StringComparison.Ordinal)) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var vertices = mesh.vertices;
                var renderNormals = mesh.normals;
                var sums = new Dictionary<Vector3, Vector3>();
                var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]];
                    Vector3 b = vertices[triangles[i + 1]];
                    Vector3 c = vertices[triangles[i + 2]];
                    Vector3 areaNormal = Vector3.Cross(b - a, c - a);
                    Add(a, areaNormal);
                    Add(b, areaNormal);
                    Add(c, areaNormal);
                }
                // TEXCOORD2 is separate from paint UV0 and secondary UVs.
                var normals = new List<Vector3>(vertices.Length);
                for (int i = 0; i < vertices.Length; i++)
                    normals.Add(sums.TryGetValue(vertices[i], out var sum) && sum.sqrMagnitude > 1e-24f
                        ? sum / Mathf.Sqrt(sum.sqrMagnitude) : renderNormals[i]);
                mesh.SetUVs(2, normals);

                void Add(Vector3 position, Vector3 normal)
                {
                    sums.TryGetValue(position, out var old);
                    sums[position] = old + normal;
                }
            }
        }

        private static void CreatePreviewScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Preview camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = .11f;
            camera.nearClipPlane = .002f;
            camera.farClipPlane = 4;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(32, 33, 36, 255);
            camera.transform.SetPositionAndRotation(new Vector3(0, .24f, -.6f), Quaternion.Euler(19, 0, 0));

            var light = new GameObject("Tabletop light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.3f;
            light.shadows = LightShadows.None;
            light.transform.rotation = new Quaternion(.418082f, -.27027258f, .13182074f, .85719514f);
            RenderSettings.sun = light;
            new GameObject("BattleMech cel preview").AddComponent<MechCelPreview>().Initialize(camera);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
    }
}
