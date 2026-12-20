# Razgriz vegetation V3

All maps resolve woods and jungle scenery from the existing terrain IDs. Light, heavy and ultra-heavy woods use the star-shaped models, including the dense star forest for heavy woods. The legacy Woods type uses light star woods. In the Map Editor, open **Terrain → Vegetation** to paint the rounded alternatives. The appearance flag is optional in version-1 saves and defaults to star woods. Paint the standard terrain entry to restore its default.

The FBX models fit the hex pitch with uniform scaling and retain their original proportions. The renderer follows ground elevation and temporarily hides vegetation on a unit's hex so both the miniature and its base stay visible. Terrain events update the affected model. The same hex collider and simulation terrain data govern picking, movement, LOS, cover and rules heights.

## Restore the local pack

1. Restore the private base Assets/RazgrizTerrain catalogue, FBXs and bundled Editor utility.
2. Run Tools/Import-RazgrizVegetation.ps1 with the -Archive argument from PowerShell. The script copies only the 27 listed FBXs and merges catalogue entries by stable model ID and material name. It preserves existing Unity metadata and leaves the ZIP intact.
3. In Unity, run **Tools → AlphaStrike → Build Razgriz Vegetation**. This invokes the supplied prefab generator and registers the nine models with their shared materials and 22%, 8% and 0% LOD thresholds.

The asset source and generated catalog, materials, prefabs and player builds stay local under the existing private-asset exclusions.
