# Map Editor

Open Menu → **Map Editor** to edit a copy of the current battlefield. The full-height sidebar keeps the header, tools, context, asset tabs, families, variants and current selection visible. The hamburger contains New, Generate, Load, Save, Duplicate, Validate, Playtest and Return. Rename the draft in the header. The dot marks unsaved edits. Click the validation icon to check the map again after changes.

**New** opens a blank Small, Standard or Large board or the River Crossing, Stacked District and Mountain Pass examples. **Generate** opens a seeded map by size and biome. **Load** opens the local map library. Returning reloads the previous scenario.

## Tools and shortcuts

| Key | Tool | How it works |
| --- | --- | --- |
| B | Draw / Place | Paint Terrain or place the selected Object. Drag a brush to group a stroke. |
| E | Erase | Clear objects, infrastructure or both. Multi-hex features are removed as a whole. |
| F | Fill | Replace the contiguous region under the pointer with the last selected terrain. |
| I | Sample | Read a terrain or installed object from the board, including water depth and elevation for terrain. |
| H | Elevation | Set a land level, move a connected water surface, or adjust its depth. |
| R | Rotate | Rotate the pending asset in 60-degree steps during Draw. Use the Rotate tool and click a placed object to rotate it in place. |
| V | Select / Move | Click an existing building or scenery object, then its new anchor. |
| Ctrl+Z / Ctrl+Y | Undo / Redo | Reverse a whole stroke or placement. |
| Ctrl+S | Save | Open the local save dialog. |

Shortcuts pause while a text input is active. Wheel zoom and painting stay outside the sidebar. Short right-click or Escape cancels the in-progress operation. Right drag orbits, middle drag pans, and Home frames the board. The System tab also offers a framing command.

## Asset browser and placement

Terrain and Objects have independently scrollable family and variant browsers. Search matches names, families and footprint or damage descriptions. Each tab remembers its family, and each family remembers its selected variant. Changing assets leaves the current tool active. Terrain has representative previews. Installed models use thumbnails rendered once per editor session.

The amber outline shows the affected hexes. Invalid placements display red. Translucent building and object ghosts follow their rotated footprint and target elevation. Select a compatible upper storey or roof accessory in the variant browser to preview and attach it to its base. System contains map dimensions, checks, elevation/depth labels, framing and the brush default.

Level adjacent road tiles connect automatically. Road variants restrict which ports can connect at the chosen rotation. Bridges use two straight banks and the existing ramp renderer for one-level differences. Use the bridge variant's Context controls for rooftop connections or deck adjustments. A bridge can be removed and rebuilt through Erase and Draw. Water components retain uniform surface elevations with independent bed depths. Placing logical structures and fieldworks uses the existing gameplay rules. Local catalog data, models and LODs remain separate from saves.

## Saving and playtesting

Save and Duplicate create versioned, readable JSON in the Maps folder under the game's persistent data path. Existing names require explicit confirmation. Atomic writes check that the destination is still the version you confirmed. Loading, replacing or leaving a dirty map prompts before discarding. Saves include terrain, road connections, fieldworks, structures, bridge entrances and stable prefab IDs. Missing local assets retain their logical buildings and native proxies.

Use Validate for terrain legality, structures, connectivity and installed footprints. Playtest opens Army Builder with the edited board. Launch rechecks the drafted forces, deployment sites and routes for the chosen mission. Return from Army Builder to keep editing, or reopen Map Editor after the playtest to resume the in-memory draft. Saved maps exclude battle progress. Scenario scripting and objective placement remain separate.

For map generation see [Procedural Maps](Procedural_Maps.md).
