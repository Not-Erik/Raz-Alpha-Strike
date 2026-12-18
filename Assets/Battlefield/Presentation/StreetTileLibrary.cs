using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    public sealed class StreetTileLibrary : ScriptableObject
    {
        [Serializable]
        public sealed class TileMesh
        {
            public int Ports;
            public Mesh Surface;
            public Mesh Deck;
        }

        [SerializeField] private TileMesh[] tiles = Array.Empty<TileMesh>();
        public IReadOnlyList<TileMesh> Tiles => tiles;

        public void SetTiles(TileMesh[] value) => tiles = (TileMesh[])value.Clone();
    }
}
