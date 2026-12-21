using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AlphaStrike.Battlefield
{
    public static class MiniatureRegionBatch
    {
        private static Queue<MechPaintCatalog.Entry> pending;
        private static string output;
        private static bool installDefaults, refreshGenerated;
        private static int count, created, preserved, drafts, failed, review, reused;
        private static readonly Dictionary<string, (byte[], float, float[])> Geometry = new();
        private static readonly Dictionary<string, float[]> AuthoredCoverage = new();

        public static string Start(string reportRoot, bool install = true, int limit = 0, bool refresh = false,
            string[] models = null)
        {
            if (pending != null || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run one region batch at a time in Edit Mode.");
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Contact sheets require a graphics device.");
            string root = Path.GetFullPath(reportRoot);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (directory.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                directory.StartsWith(Path.GetFullPath(MechGameplayVisuals.PaintRoot) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use a local report folder outside the project and paint store.");
            output = Path.Combine(root, "MiniatureRegions-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(output);
            CopyPaintBackup(MechGameplayVisuals.PaintRoot, Path.Combine(output, "Backup", "MiniaturePaint"));
            var entries = MechPaintCatalog.Load().GroupBy(entry => (entry.chassisId, entry.assetId))
                .Select(group => group.First()).ToArray();
            if (models != null)
                entries = entries.Where(entry => models.Contains(entry.DisplayName, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (entries.Length == 0) throw new InvalidOperationException("No prepared miniature assets are installed.");
            if (limit > 0) entries = entries.Take(limit).ToArray();
            installDefaults = install;
            refreshGenerated = refresh && install;
            Geometry.Clear();
            AuthoredCoverage.Clear();
            foreach (var entry in entries) ReadAuthoredCoverage(entry);
            count = entries.Length;
            created = preserved = drafts = failed = review = reused = 0;
            pending = new Queue<MechPaintCatalog.Entry>(entries);
            File.WriteAllText(Path.Combine(output, "Models.tsv"),
                "Number\tModel\tMotive\tStatus\tConfidence\tPrimary\tSecondary\tTertiary\tCockpit\tWeapons\tMechanical\tExhausts\tLOD0–2 palette verification\tNotes\n");
            EditorApplication.update += ProcessNext;
            return output;
        }

        private static void CopyPaintBackup(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            if (!Directory.Exists(source)) return;
            foreach (string file in Directory.EnumerateFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            foreach (string directory in Directory.EnumerateDirectories(source))
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                    CopyPaintBackup(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        private static MechRegionTemplates Templates(MechPaintCatalog.Entry entry, out MechPaintSchemes schemes)
        {
            schemes = new MechPaintSchemes(MechGameplayVisuals.PaintRoot, entry.chassisId, entry.assetId, entry.Resolution);
            return new MechRegionTemplates(schemes.Folder, entry.chassisId, entry.assetId, entry.Resolution);
        }

        private static string Family(MechPaintCatalog.Entry entry) =>
            string.IsNullOrEmpty(entry.motive) ? "mech" : entry.motive;

        private static void ReadAuthoredCoverage(MechPaintCatalog.Entry entry)
        {
            try
            {
                var templates = Templates(entry, out _);
                if (!templates.HasDefault || Generated(templates)) return;
                var areas = Measure(templates.Load(MechRegionTemplates.DefaultName));
                if (areas.Sum() == 0) return;
                if (!AuthoredCoverage.TryGetValue(Family(entry), out var grouped))
                    AuthoredCoverage.Add(Family(entry), grouped = new float[areas.Length]);
                for (int i = 1; i < areas.Length; i++) grouped[i] += areas[i];
            }
            catch (Exception error) { Debug.LogWarning($"Region reference {entry.DisplayName}: {error.Message}"); }
        }

        private static void ProcessNext()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (pending.Count == 0)
            {
                EditorApplication.update -= ProcessNext;
                pending = null;
                Geometry.Clear();
                MechGameplayVisuals.InvalidateSavedVisuals();
                File.WriteAllText(Path.Combine(output, "Summary.txt"),
                    $"Models: {count}\nNew default templates: {created}\nExisting assignments preserved: {preserved}\n" +
                    $"Protected or unverified models with draft masks: {drafts}\nFailed: {failed}\nManual review: {review}\n" +
                    $"Shared geometry results reused: {reused}\nAuthored reference families: {AuthoredCoverage.Count}\n");
                WriteGallery();
                Debug.Log($"Miniature region batch finished. {output}");
                return;
            }

            int index = count - pending.Count + 1;
            var entry = pending.Dequeue();
            string line;
            try { line = Process(entry, index); }
            catch (Exception error)
            {
                failed++;
                line = $"Failed\t\t\t\t\t\t\t\t\t\t{Cell(error.Message)}";
                Debug.LogError($"Miniature regions {entry.DisplayName}: {error}");
            }
            File.AppendAllText(Path.Combine(output, "Models.tsv"),
                $"{index}\t{Cell(entry.DisplayName)}\t{Family(entry)}\t{line}\n");
        }

        private static string Process(MechPaintCatalog.Entry entry, int index)
        {
            var prefab = Resources.Load<GameObject>(entry.modelPath);
            if (prefab == null || !prefab.TryGetComponent<LODGroup>(out var group) || group.lodCount != 3)
                throw new InvalidDataException("Expected a registered model with three LODs.");
            var source = group.GetLODs()[0].renderers.Single();
            var mesh = source.GetComponent<MeshFilter>().sharedMesh;
            var templates = Templates(entry, out var schemes);
            var mask = MechPaintDocument.NewTexture(entry.Resolution, categorical: true);
            try
            {
                string status;
                float confidence;
                float[] coverage;
                var notes = new List<string>();
                bool newDefault = false, draftOnly = false;
                bool canRefresh = refreshGenerated && schemes.Names().Length == 0 && Generated(templates);
                if (templates.HasDefault && !canRefresh)
                {
                    preserved++;
                    SetMask(mask, templates.Load(MechRegionTemplates.DefaultName));
                    coverage = Measure(mask.GetPixels32());
                    status = Generated(templates) ? "Preserved generated default" : "Preserved default";
                    confidence = 1;
                }
                else if (TryReadImported(entry, out var imported, notes))
                {
                    preserved++;
                    SetMask(mask, imported);
                    coverage = Measure(imported);
                    status = "Preserved imported mask";
                    confidence = 1;
                }
                else
                {
                    var surface = new MechPaintSurface(mesh, entry.Resolution);
                    var orientation = Matrix4x4.Rotate(Quaternion.Euler(0, entry.VisualYaw, 0)) *
                        source.transform.localToWorldMatrix;
                    bool missileCarrier = entry.chassis is "LRM Carrier" or "SRM Carrier";
                    var result = MiniatureRegionGeometry.Classify(mesh, surface, orientation, entry.motive,
                        missileCarrier, Geometry, out bool shared);
                    if (shared) reused++;
                    confidence = result.Confidence;
                    var pixels = Bake(surface, result.Labels);
                    coverage = Measure(pixels);
                    SetMask(mask, pixels);
                    draftOnly = !installDefaults || schemes.Names().Length > 0 ||
                        (Directory.Exists(templates.Folder) && !canRefresh) || notes.Count > 0;
                    newDefault = !draftOnly;
                    status = draftOnly ? "Draft only" : canRefresh ? "Refreshed generated default" : "New default";
                    if (draftOnly) notes.Add(installDefaults ? "Existing region or paint data kept" : "Preview run");
                    if (!AuthoredCoverage.TryGetValue(Family(entry), out var reference))
                        notes.Add("No authored reference for this family");
                    else if (Mathf.Abs(reference[1] / reference.Sum() - coverage[1]) > .2f)
                        notes.Add("Primary coverage differs from authored references");
                    if (result.Coverage[1] < .48f) notes.Add("Primary armor below 48% of surface");
                    if (coverage[2] < .008f || coverage[MechRegionDocument.TertiaryId] < .004f)
                        notes.Add("Sparse secondary or tertiary accents");
                    if (confidence < .70f) notes.Add("Low geometry confidence");
                }

                bool[] levels = MiniatureRegionSheets.Render(prefab, entry, mask, output, index);
                if (levels.Any(level => !level)) notes.Add("One or more LODs did not show the palette change");
                if (newDefault && levels.All(level => level) && schemes.Names().Length == 0 &&
                    (!templates.HasDefault || (canRefresh && Generated(templates))))
                {
                    templates.Save(MechRegionTemplates.DefaultName, mask);
                    if (!templates.Load(MechRegionTemplates.DefaultName).SequenceEqual(mask.GetPixels32()))
                        throw new InvalidDataException("Saved mask did not round-trip.");
                    File.WriteAllLines(Marker(templates), Fingerprint(templates));
                    created++;
                }
                else if (draftOnly || newDefault)
                {
                    var draft = new MechRegionTemplates(Path.Combine(output, "Candidates", entry.chassisId),
                        entry.chassisId, entry.assetId, entry.Resolution);
                    draft.Save("Batch candidate", mask);
                    status = "Draft only";
                    drafts++;
                }
                if (notes.Count > 0) review++;
                string values = string.Join("\t", new[] { 1, 2, MechRegionDocument.TertiaryId, 3, 4, 5, 6 }
                    .Select(id => coverage[id].ToString("P1", CultureInfo.InvariantCulture)));
                return $"{status}\t{confidence.ToString("F2", CultureInfo.InvariantCulture)}\t{values}\t" +
                    $"{string.Join("/", levels.Select(level => level ? "pass" : "review"))}\t{Cell(string.Join("; ", notes))}";
            }
            finally { Object.DestroyImmediate(mask); }
        }

        private static string DefaultTemplate(MechRegionTemplates templates) =>
            Path.Combine(templates.Folder, MechPaintSchemes.FolderName("template-", MechRegionTemplates.DefaultName));

        private static string Marker(MechRegionTemplates templates) => Path.Combine(DefaultTemplate(templates), ".automated");

        private static string[] Fingerprint(MechRegionTemplates templates)
        {
            string folder = DefaultTemplate(templates);
            return new[] { "regions.json", "regions.png" }
                .Select(file => MechPaintSchemes.Hash(File.ReadAllBytes(Path.Combine(folder, file)))).ToArray();
        }

        private static bool Generated(MechRegionTemplates templates) =>
            File.Exists(Marker(templates)) &&
            File.ReadAllLines(Marker(templates)).SequenceEqual(Fingerprint(templates), StringComparer.OrdinalIgnoreCase);

        internal static Color32[] Bake(MechPaintSurface surface, byte[] labels)
        {
            var pixels = new Color32[surface.Owners.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                int owner = surface.Owners[i];
                if (owner < 0 && surface.Padding[i] >= 0) owner = surface.Owners[surface.Padding[i]];
                if (owner >= 0) pixels[i] = MechRegionDocument.Encode(labels[owner]);
            }
            return pixels;
        }

        private static float[] Measure(Color32[] pixels)
        {
            var counts = new float[MechRegionDocument.Definitions.Length];
            foreach (var pixel in pixels) if (pixel.r > 0 && pixel.r < counts.Length) counts[pixel.r]++;
            float total = Mathf.Max(1, counts.Sum());
            for (int i = 1; i < counts.Length; i++) counts[i] /= total;
            return counts;
        }

        private static bool TryReadImported(MechPaintCatalog.Entry entry, out Color32[] pixels, List<string> notes)
        {
            pixels = null;
            var source = Resources.Load<Texture2D>(entry.AssetFolder + "/Region_ID");
            if (source == null) return false;
            var texture = MechPaintDocument.NewTexture(entry.Resolution, true);
            try
            {
                string path = AssetDatabase.GetAssetPath(source);
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path)))
                    throw new InvalidDataException("Could not inspect the imported Region_ID.");
                var imported = texture.GetPixels32();
                if (!Array.Exists(imported, pixel => pixel.r != 0 || pixel.g != 0 || pixel.b != 0)) return false;
                string backup = Path.Combine(output, "Backup", "Imported", entry.chassisId);
                Directory.CreateDirectory(backup);
                File.Copy(path, Path.Combine(backup, "Region_ID.png"));
                if (texture.width != entry.Resolution || texture.height != entry.Resolution ||
                    Array.Exists(imported, pixel => pixel.r >= MechRegionDocument.Definitions.Length ||
                        (pixel.r != 0 && !pixel.Equals(MechRegionDocument.Encode(pixel.r))) || pixel.g != 0 || pixel.b != 0))
                {
                    notes.Add("Imported region data has an unsupported encoding");
                    return false;
                }
                for (int i = 0; i < imported.Length; i++) if (imported[i].r == 0) imported[i] = default;
                pixels = imported;
                return true;
            }
            finally { Object.DestroyImmediate(texture); }
        }

        private static void SetMask(Texture2D mask, Color32[] pixels)
        {
            mask.SetPixels32(pixels);
            mask.Apply(false);
        }

        private static string Cell(string value) => value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        private static void WriteGallery()
        {
            var html = new System.Text.StringBuilder("<meta charset=utf-8><title>Miniature region contact sheets</title>" +
                "<style>body{background:#202024;color:white;font:15px sans-serif}section{display:grid;" +
                "grid-template-columns:repeat(auto-fit,minmax(500px,1fr));gap:12px}article{background:#303036;padding:10px}" +
                "img{max-width:100%;height:auto}p{margin:4px 0}</style>" +
                "<h1>Miniature region contact sheets</h1><p>Columns: front / rear / side. " +
                "Rows: warm / cool / field palettes (LOD0).</p><section>");
            foreach (var row in File.ReadLines(Path.Combine(output, "Models.tsv")).Skip(1))
            {
                string[] fields = row.Split('\t');
                string file = $"View-{int.Parse(fields[0], CultureInfo.InvariantCulture):D3}.png";
                html.Append("<article><p>").Append(System.Net.WebUtility.HtmlEncode($"{fields[0]}. {fields[1]} — {fields[3]}"))
                    .Append("</p>");
                if (File.Exists(Path.Combine(output, "Views", file)))
                    html.Append("<img loading=lazy width=480 height=480 src=\"Views/").Append(file).Append("\">");
                html.Append("</article>");
            }
            File.WriteAllText(Path.Combine(output, "ContactSheets.html"), html.Append("</section>").ToString());
        }
    }
}
