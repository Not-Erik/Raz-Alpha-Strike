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
        [Serializable]
        private sealed class ReferenceCatalog
        {
            public Reference[] models;
        }

        [Serializable]
        private sealed class Reference
        {
            public string id, chassis, variant, resolvedPage, provider, searchUrl, review;
            public ReferenceImage[] images;
            public MiniatureRegionGeometry.Selection[] selections;
        }

        [Serializable]
        private sealed class ReferenceImage
        {
            public string url;
        }

        private static Queue<MechPaintCatalog.Entry> pending;
        private static string output;
        private static bool installDefaults, refreshGenerated;
        private static int count, created, preserved, drafts, failed, review, annotated;
        private static Dictionary<string, Reference> references;

        public static string Start(string reportRoot, string referenceFile, bool install = true, int limit = 0, bool refresh = false,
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
            refreshGenerated = refresh;
            references = JsonUtility.FromJson<ReferenceCatalog>(File.ReadAllText(referenceFile)).models
                .ToDictionary(reference => reference.id, StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (!references.TryGetValue(entry.chassisId, out var reference) ||
                    string.IsNullOrWhiteSpace(reference.chassis) || string.IsNullOrWhiteSpace(reference.variant))
                    throw new InvalidDataException($"Missing chassis or variant research for {entry.DisplayName}.");
                foreach (var selection in reference.selections ?? Array.Empty<MiniatureRegionGeometry.Selection>())
                    if (string.IsNullOrWhiteSpace(reference.review) ||
                        !ReferenceUrls(reference).Contains(selection.source, StringComparer.Ordinal))
                        throw new InvalidDataException($"Unrecorded component reference for {entry.DisplayName}.");
            }
            count = entries.Length;
            created = preserved = drafts = failed = review = annotated = 0;
            pending = new Queue<MechPaintCatalog.Entry>(entries);
            File.WriteAllText(Path.Combine(output, "Models.tsv"),
                "Number\tModel\tMotive\tStatus\tChassis\tVariant or sculpt designation\tPrimary\tMachinery\tCockpit\tWeapons\tLOD0–2 palette verification\tReview\tReference URLs\tSearch URL\n");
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

        private static IEnumerable<string> ReferenceUrls(Reference source) =>
            new[] { source.resolvedPage, source.provider }.Concat(
                (source.images ?? Array.Empty<ReferenceImage>()).Select(image => image.url))
                .Where(url => !string.IsNullOrWhiteSpace(url)).Distinct(StringComparer.Ordinal);

        private static void ProcessNext()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (pending.Count == 0)
            {
                EditorApplication.update -= ProcessNext;
                pending = null;
                MechGameplayVisuals.InvalidateSavedVisuals();
                File.WriteAllText(Path.Combine(output, "Summary.txt"),
                    $"Models: {count}\nNew default templates: {created}\nExisting assignments preserved: {preserved}\n" +
                    $"Protected or unverified models with draft masks: {drafts}\nFailed: {failed}\nManual review: {review}\n" +
                    $"Models with applied component evidence: {annotated}\n");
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
                var reference = references[entry.chassisId];
                line = Row("Failed", reference, new float[8], "", new[] { Cell(error.Message) });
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
                var reference = references[entry.chassisId];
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
                }
                else if (TryReadImported(entry, out var imported, notes))
                {
                    preserved++;
                    SetMask(mask, imported);
                    coverage = Measure(imported);
                    status = "Preserved imported mask";
                }
                else
                {
                    bool protectImportedMask = notes.Count > 0;
                    var surface = new MechPaintSurface(mesh, entry.Resolution);
                    var rotation = Matrix4x4.Rotate(Quaternion.Euler(0, entry.VisualYaw, 0));
                    var orientation = rotation * source.transform.localToWorldMatrix;
                    var bounds = MiniatureRegionGeometry.ModelBounds(group.GetLODs(), rotation);
                    var labels = MiniatureRegionGeometry.Classify(mesh, surface, orientation, bounds, reference.selections, notes);
                    var pixels = Bake(surface, labels);
                    coverage = Measure(pixels);
                    SetMask(mask, pixels);
                    draftOnly = !installDefaults || schemes.Names().Length > 0 ||
                        (Directory.Exists(templates.Folder) && !canRefresh) || protectImportedMask;
                    newDefault = !draftOnly;
                    status = draftOnly ? "Draft only" : canRefresh ? "Refreshed generated default" : "New default";
                    if (draftOnly) notes.Add(installDefaults ? "Existing region or paint data kept" : "Preview run");
                    if (reference.selections == null || reference.selections.Length == 0)
                        notes.Add("Primary only. Component boundaries require manual confirmation");
                    else if (coverage[1] < 1) annotated++;
                    foreach (int region in (reference.selections ?? Array.Empty<MiniatureRegionGeometry.Selection>())
                        .Select(selection => selection.region).Distinct())
                        if (coverage[region] == 0) notes.Add($"No paintable coverage for region {region}");
                    if (coverage[2] != 0 || coverage[6] != 0 || coverage[MechRegionDocument.TertiaryId] != 0)
                        throw new InvalidDataException("Batch used a region outside the four-region policy.");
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
                if (notes.Count > 0 || !string.IsNullOrWhiteSpace(reference.review)) review++;
                return Row(status, reference, coverage, string.Join("/", levels.Select(level => level ? "pass" : "review")), notes);
            }
            finally { Object.DestroyImmediate(mask); }
        }

        private static string Row(string status, Reference reference, float[] coverage, string lods, IEnumerable<string> notes)
        {
            string values = string.Join("\t", new[] { 1, 5, 3, 4 }.Select(id => coverage[id].ToString("P2", CultureInfo.InvariantCulture)));
            return $"{status}\t{Cell(reference.chassis)}\t{Cell(reference.variant)}\t{values}\t{lods}\t" +
                $"{Cell(string.Join(". ", new[] { reference.review }.Concat(notes).Where(note => !string.IsNullOrWhiteSpace(note))))}\t" +
                $"{Cell(string.Join(" ", ReferenceUrls(reference)))}\t{Cell(reference.searchUrl ?? "")}";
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
                "Rows: three diagnostic palettes (LOD0). Top row: Primary slate, Machinery magenta, " +
                "Cockpit cyan, Weapons amber.</p><section>");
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
