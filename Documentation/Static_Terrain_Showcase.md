# Static terrain showcase

Open **Menu → Scenarios → Static terrain showcase**. The 48×17 map includes a meadow, variable-depth river, rough ridge and a desert surfacing zone. Desert shares Clear movement and LOS rules. Grass appears on eligible Clear hexes, excluding roads, bridge approaches and structural footprints. Elevation stays authoritative in the battlefield map.

The local Razgriz archive contains both **RazgrizGrass** and **RazgrizTerrain**. Keep the original archive. Extract it into `Library/StaticTerrainSource` so that it contains both folders under `Assets`. Run **Tools → AlphaStrike → Import Static Terrain Pack**, allow compilation, then run **Register Static Terrain Pack** from the same menu. The supplied scripts and art and the generated material, prefab and catalog are local assets. Keep them out of Git unless redistribution rights are confirmed. A checkout without this pack uses ordinary terrain.

The supplied grass renderer places 96 deterministic, inset clumps per eligible hex with three GPU-instanced meshes, chunk bounds and up to 511 instances per batch. It rebuilds on map or terrain changes. Grass has no colliders or animation. Terrain textures use world-space repeat, mipmaps, trilinear filtering and 4× anisotropy. Water retains its existing surface heights, depth palette and blending, with the supplied texture modulating the surface.

Launch the Windows player with `--benchmark-static-terrain` to measure the same full map first without and then with grass. The player prints resolution, adapter, clumps, batches, FPS, frame time and available renderer counters to its log and exits. `--static-terrain-showcase` opens the scenario directly.
