# Phase 5B map editor

Open Menu → **Map Editor** to edit a copy of the current battlefield. **New** opens a blank Small, Standard or Large map, or the River Crossing, Stacked District and Mountain Pass examples. **Generate** opens a new seeded map by size and biome. **Load** opens a map from the local library. Returning to the previous scenario reloads that scenario.

## Tools

- Choose a terrain swatch and click or drag across the board. The minus and plus buttons set the brush radius in hexes. Fill replaces a connected region of the clicked terrain with the selected swatch. Sample reads the clicked terrain, level and water depth.
- Elevation applies an absolute level. On water it moves the connected surface and preserves physical depth. Depth changes the bed without changing the surface. A water component always has one surface.
- Road painting connects level adjacent road hexes. For a bridge, select two straight dry banks. The existing ramp renderer handles one-level approach differences. To adjust an existing bridge, select its deck with the deck-level tool. Invalid edits leave the previous layout available. The optional rooftop connection uses the existing bridge and building geometry rules.
- Choose a building profile and height, or use Fortify for a wall or infantry fieldworks. Assets lists installed ground prefabs and trenches. Rotate with **R** before placing. Click Stack and the base to choose a compatible upper storey. Multi-hex placement checks the full rotated footprint. Erase removes the whole selected feature and its associated fieldworks, or an individual road or fieldwork hex.
- Overlay toggles land elevations and water depths. Camera panning, wheel zoom, right-drag rotation and **F** to frame the map are available. Use **Ctrl+Z** and **Ctrl+Y** to undo/redo, with a whole pointer stroke as one undo operation.

## Saving and playtesting

**Save** and **Duplicate** create versioned, readable JSON in the Maps folder under the game's persistent data path. Existing names require explicit confirmation. Save writes atomically and refuses a changed destination. Loading, replacing or leaving a dirty map prompts before discarding. Saved data contains hexes, road connections, fieldworks, structures, bridge entrances and stable prefab IDs. Local private packages remain separate. A missing catalog leaves logical structures and usable native proxies. The editor can report missing or mismatched installed visuals.

Use **Validate** for terrain legality, structures, connectivity and installed footprint checks. **Playtest** opens Army Builder with the edited map fixed as the board. Set both forces and battle options normally. Launch rechecks the actual roster, deployment sites and route availability. A mission requires its existing canonical site cells to fit. The editor contains no mission scripting or objective placement tools. Return from Army Builder to keep editing, or open Map Editor once more after the playtest to resume the in-memory draft. Saved maps do not include battle progress.

For seeded terrain alone see [Procedural Maps](Procedural_Maps.md). Map package import/export and scenario authoring remain separate milestones.
