using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public static class GameAudioImport
    {
        private const string Root = "Assets/Audio/";
        private const string PreviousCatalog = Root + "RazgrizAudioCatalog.asset";
        public const string CatalogPath = Root + "Resources/RazgrizAudioCatalog.asset";

        [Serializable]
        private sealed class Manifest
        {
            public int version;
            public Source[] entries;
        }

        [Serializable]
        private sealed class Source
        {
            public string id, eventId, relativePath;
            public GameAudioCatalog.Kind kind;
        }

        [MenuItem("AlphaStrike/Register Razgriz Audio")]
        public static void Register()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "RazgrizAudioSources.json");
            var manifest = file == null ? null : JsonUtility.FromJson<Manifest>(file.text);
            if (manifest?.version != 1 || manifest.entries == null || manifest.entries.Length == 0)
                throw new InvalidDataException("Restore the verified Razgriz audio archive before registering.");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            var entries = new GameAudioCatalog.Entry[manifest.entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var source = manifest.entries[i];
                if (source == null || string.IsNullOrWhiteSpace(source.id) || !ids.Add(source.id) ||
                    string.IsNullOrWhiteSpace(source.eventId) || !Enum.IsDefined(typeof(GameAudioCatalog.Kind), source.kind) ||
                    string.IsNullOrEmpty(source.relativePath) || source.relativePath.Contains("..") ||
                    !(source.relativePath.StartsWith("SFX/", StringComparison.Ordinal) ||
                      source.relativePath.StartsWith("Music/", StringComparison.Ordinal)) || !paths.Add(source.relativePath))
                    throw new InvalidDataException("Invalid or duplicate audio manifest entry.");

                string path = Root + source.relativePath;
                if (AssetImporter.GetAtPath(path) is not AudioImporter importer)
                    throw new FileNotFoundException("Missing Unity audio source: " + path);
                Configure(importer, source.kind);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null || clip.samples <= 0 || clip.channels <= 0 || clip.frequency <= 0)
                    throw new InvalidDataException("Unity cannot decode " + path);
                entries[i] = new GameAudioCatalog.Entry { id = source.id, eventId = source.eventId, kind = source.kind, clip = clip };
            }

            if (!AssetDatabase.IsValidFolder(Root + "Resources")) AssetDatabase.CreateFolder("Assets/Audio", "Resources");
            if (AssetDatabase.LoadAssetAtPath<GameAudioCatalog>(PreviousCatalog) != null &&
                AssetDatabase.LoadAssetAtPath<GameAudioCatalog>(CatalogPath) == null)
            {
                string problem = AssetDatabase.MoveAsset(PreviousCatalog, CatalogPath);
                if (!string.IsNullOrEmpty(problem)) throw new IOException(problem);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<GameAudioCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<GameAudioCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            string credits = Root + "Music/MUSIC_CREDITS.txt";
            string packagedCredits = Root + "Resources/RazgrizMusicCredits.txt";
            if (File.Exists(credits))
            {
                File.Copy(credits, packagedCredits, overwrite: true);
                AssetDatabase.ImportAsset(packagedCredits, ImportAssetOptions.ForceSynchronousImport);
            }
            catalog.SetEntries(entries);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"Registered {entries.Length} Razgriz clips with stable IDs.");
        }

        private static void Configure(AudioImporter importer, GameAudioCatalog.Kind kind)
        {
            bool music = kind is GameAudioCatalog.Kind.CombatTrack or GameAudioCatalog.Kind.MenuLoop;
            var expected = new AudioImporterSampleSettings
            {
                loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad,
                compressionFormat = AudioCompressionFormat.PCM,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = !music,
                quality = 1
            };
            if (importer.defaultSampleSettings.Equals(expected) && !importer.forceToMono &&
                !importer.ambisonic && importer.loadInBackground == music)
                return;
            importer.defaultSampleSettings = expected;
            importer.forceToMono = false;
            importer.ambisonic = false;
            importer.loadInBackground = music;
            importer.SaveAndReimport();
        }
    }
}
