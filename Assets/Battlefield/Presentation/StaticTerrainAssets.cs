using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class StaticTerrainAssets : ScriptableObject
    {
        internal const string ResourceKey = "StaticTerrain/RazgrizStaticTerrain";
        public Texture2D Grass, Rough, Water, Desert;
        public GameObject MeadowPrefab;
    }
}
