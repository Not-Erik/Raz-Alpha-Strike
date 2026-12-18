using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class ParallaxTerrainLibrary : ScriptableObject
    {
        public const string ResourceKey = "ParallaxTerrain/Library";
        [System.Serializable]
        public sealed class Entry
        {
            public string id;
            public Material material;
        }

        public Entry[] materials;
    }
}
