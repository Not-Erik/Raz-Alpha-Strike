# Phase 5A procedural battlefields

In Army Builder, open **Map generation** to switch between Existing and Procedural. Choose a signed 32-bit map seed, a primary biome and optional transition biome. Elevation, vegetation, water, roughness, roads, urban density and clustering are editable from 0 to 100. **Preview procedural map** shows terrain, structures, road connections, tinted mission approach zones and public objectives. Hidden objectives appear only as ordinary terrain or buildings. **Regenerate** advances the map seed and updates the preview. **Use map** enables the current recipe. Changes to the roster, side, mission, rules or map size are validated again at launch. Map seeds are independent of the battle RNG and the mission's own layout seed.

Menu → Scenarios includes three playable maps:

- **Generated · River valley**. Small Breakthrough with a wooded transition, variable river/lake depth, and a road crossing.
- **Generated · Industrial district**. Standard Objective Raid with connected streets, modular buildings, and mission cargo.
- **Generated · Alpine frontier**. Large Recon with an arctic-to-mountain transition, high ground, and deeper water.

## Terrain and validation

Small, Standard and Large use the existing 16/32/48 × 17 grid. Layered, seeded integer fields shape ridges, valleys and clustered vegetation. A broad irregular transition between biome pools avoids a straight boundary. The eleven biome presets cover the existing terrain catalog, including advanced terrain when its battle rules are enabled. Densities influence feature frequency. A moderate water setting introduces a river and a lake. The water surface stays flat, with depth tracked separately. Map validation preserves dry circulation around the edges and legal approaches to the center and mission sites.

Roads are a connected graph of reciprocal hex edges. Bank entrances and bridge decks are straight. The existing ramp renderer is used when the road lies below the deck. The remaining road segments and bridges use the existing street library, terrain shaders and gameplay structures. City districts pick level, unoccupied footprints. The optional local Razgriz catalog supplies matching prefabs and LODs, including compatible apartment stacks and ruins where present. The same generated structures use native proxy meshes when the catalog or matching model is unavailable. Geometry does not determine movement, clearance, LOS, CF or collapse.

Mission site placement, home edges, turns, deployment, reinforcement, and exit windows use the same framework as handcrafted battles. The generator reserves slots for the actual rosters, protects required site approaches, and checks ground connectivity, landing or movement access, and exit availability. Connectivity is a multi-activation check. It does not certify that every objective can be completed before its deadline or that a contested reinforcement lane will remain open. The validator tries up to eight derived layouts per seed and reports the reason when it cannot accept one. The immutable recipe and board representation are versioned independently of Unity presentation. A new battle materializes a fresh board. Visual and headless Army Builder modes share the recipe and placements.

Use the [Map Editor](Map_Editor.md) to edit a copy of a generated map. Map package import/export, combined handmade/procedural search and advanced required feature tags are later work. The Existing source and handcrafted scenarios retain their current behavior. Local Razgriz packs and asset-inclusive builds remain private.
