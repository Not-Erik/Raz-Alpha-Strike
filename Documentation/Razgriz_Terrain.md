# Razgriz terrain asset pack

Open **Menu > Scenarios > Razgriz terrain showcase**. The showcase is available when the private pack is registered. It contains a paved road network, a two-hex apartment and matching upper module, a rooftop accessory, a five-hex ’Mech bay, an elevated greenhouse, a woods hex, and an excavation. Allied and Enemy units use the existing turn sequence and movement planner. Damage to supported structures swaps their visual to the linked ruin when the existing rules collapse them.

## Restore the private pack

1. Keep the original archive. Extract only the archive's `Assets/RazgrizTerrain/Models` FBXs, `Assets/RazgrizTerrain/Editor` utility and `Assets/RazgrizTerrain/catalog.json` into the corresponding project directory. The alternative GLB files are excluded.
2. In Unity, run **Tools > Razgriz Terrain > Build LOD Prefabs** to generate the source materials and three-level LODGroups.
3. Run **Tools > AlphaStrike > Register Razgriz Terrain** to create the Resources catalog with stable IDs and prefab references. The original catalog remains the complete source for placement metadata and artwork. Keep the private package and derived player builds local unless redistribution rights are confirmed.

## Placement and rendering

The placement adapter uses the existing hex center pitch of √3 Unity units. It converts the imported FBX X reflection, places the first catalog cell at the requested anchor, and uses one alignment turn plus six 60° facings. Height uses the existing 0.775-unit terrain step and the catalog's 0.39609994-unit riser. Multi-hex buildings are placed once at their footprint centroid, with native building height, CF, occupancy, targeting, LOS and collapse determined by the authored map. Modular features use the catalog stack increments and compatible footprints. Units inside buildings retain the existing cutaway view, and forest detail yields to occupying units.

Roads use the FBX strip geometry and painted material colors. The existing street shader projects the baked hex border across the strip at plane height. There is no full road substrate. The pack includes no dedicated bridge meshes. Existing bridge decks, approaches, ramps and rules remain in use.

The excavation uses a recessed render surface beneath the FBX model, leaving the baked border intact. Picking and gameplay continue to use the ordinary hex collider and authored rough tile at elevation zero. The transparent greenhouse material comes from the pack. The three LOD thresholds are 22%, 8% and 0%. Road connectors share mesh geometry across levels so changes in zoom preserve their seams.
