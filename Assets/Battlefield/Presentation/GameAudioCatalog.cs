using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    /// <summary>Clip references for the audio integration. The catalog has no playback behavior.</summary>
    public sealed class GameAudioCatalog : ScriptableObject
    {
        public enum Kind { OneShot, MovementLoop, CombatTrack, MenuLoop }

        [Serializable]
        public sealed class Entry
        {
            public string id;
            public string eventId;
            public Kind kind;
            public AudioClip clip;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        private Dictionary<string, AudioClip> byId;
        public IReadOnlyList<Entry> Entries => entries;

        public bool TryGetClip(string id, out AudioClip clip)
        {
            if (byId == null)
            {
                byId = new Dictionary<string, AudioClip>(entries.Length, StringComparer.Ordinal);
                foreach (var entry in entries) byId.Add(entry.id, entry.clip);
            }
            clip = null;
            return id != null && byId.TryGetValue(id, out clip) && clip != null;
        }

#if UNITY_EDITOR
        public void SetEntries(Entry[] imported)
        {
            entries = imported;
            byId = null;
        }
#endif
    }
}
