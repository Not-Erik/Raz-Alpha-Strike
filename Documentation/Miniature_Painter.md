# Model Editor and Miniature Painter

Open **Menu → Database Editor → Unit Models**. Select a model, inspect the live preview, and open **Model Editor**. The left sidebar contains Dev Regions and temporary Recolor. Pick Triangle, Surface or Whole, assign or remove regions, and manage template files. Saving a replacement default prompts for confirmation when a template or paint schemes already exist. Stable region IDs keep existing paint compatible.

Model yaw is at the bottom of the sidebar. The hex and amber marker show visual forward (+Z). Right-drag orbits the camera and the wheel zooms. Set yaw in 1° increments, use ±5°, or restore automatic alignment. **Save alignment** records a per-model angle across every LOD.

Use **Army Builder → Paint** for an individual roster unit, or **Database Editor → Units → Paint / Recolor** for a variant default. Both expose Paint and Recolor. These tools and the Model Editor's temporary Recolor share three numeric RGB fields (0–255), a six-digit HEX field and the palette. All show the same selected color. Out-of-range RGB values clamp when the field is committed. Reusable schemes still use **Save / export**, **Browse** and **Load**. **Apply to Unit** stores a durable appearance reference. Individual customization takes precedence over variant paint, and paint references stay bound to their model.

Ctrl+Z and Ctrl+Y undo and redo across paint, recolor and region steps. Mouse 4 and Mouse 5 provide the same commands. A continuous stroke is one step. Alignment and palette edits also participate. Saving a reusable file or exporting a template is an explicit file operation. Returning prompts before discarding unsaved work.

Both modes share the embedded scene, materials, brush, LODs and existing files. Paint schemes and region templates retain their original storage under `Application.persistentDataPath/MiniaturePaint`. Custom colors keep their existing player preference. Restore private prepared models through **Tools → AlphaStrike → Import prepared painting collection**.

## Tactical alpha visual coverage

The local prepared catalog provides 136 miniature prefabs with three LODs. Eligible BattleMech variants use exact assignments or existing cosmetic substitutes. Vehicles, VTOLs, IndustrialMechs, infantry and battle armor retain silhouette proxies unless explicitly assigned an installed model. Missing assignments on these profiles resolve to the same proxy in the model preview and battlefield. Objective markers and cargo use existing generic props.
