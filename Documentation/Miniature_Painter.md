# Model Editor and Miniature Painter

Assign **Tertiary** in Dev Regions with the same selection and brush tools as Primary and Secondary. Save the default template to use the region on that model in Army Builder and campaign Recolor. Tertiary has its own color and **Use base** option, shared by all LODs and miniature previews.

Tertiary appends region ID 7. Existing IDs 0–6 and mask pixels stay intact. Seven-color schemes load with Tertiary set to the base color, and paint-only schemes still load.

## Batch region assignment

In an idle Editor with graphics enabled, run `MiniatureRegionBatch.Start("D:/UnityDev/Reports")` through Pipeline `script eval` using a C# file. Pass `false, 3` after the report path to review a three-model sample without installing defaults. The Editor processes one registered model per update. Check the timestamped report folder for completion, the backup, the per-model TSV and the front/rear/side contact sheets.

The batch welds UV seams through the painter's existing topology, keeps connected shells and surface panels together, and uses position, symmetry and normals to propose geometric region labels. The resulting mask uses the existing LOD0 UV rasterizer and is checked with contrasting palettes on LOD0–2. The report records confidence, coverage, missing authored references and models needing review. Existing default and imported masks are preserved. Models with other templates or paint schemes receive review candidates in the report folder. The batch never writes meshes, UVs, materials or gameplay mappings.

To refresh a prior batch deliberately, pass `true, 0, true` after the report path. Refresh requires matching fingerprints for the generated PNG and metadata, and no saved scheme for that model. Any edit or replacement invalidates the fingerprints. The automatically generated masks, backups and contact sheets stay local.

Battlefield visuals and shared miniature previews load the mask only when the applied scheme recolors a region. The painter still loads the full template for editing.

Open **Menu → Database Editor → Unit Models**. Select a model, inspect the live preview, and open **Model Editor**. The left sidebar contains Dev Regions and temporary Recolor. Pick Triangle, Surface or Whole, assign or remove regions, and manage template files. Saving a replacement default prompts for confirmation when a template or paint schemes already exist. Stable region IDs keep existing paint compatible.

Model yaw is at the bottom of the sidebar. The hex and amber marker show visual forward (+Z). Right-drag orbits the camera and the wheel zooms. Set yaw in 1° increments, use ±5°, or restore automatic alignment. **Save alignment** records a per-model angle across every LOD.

Use **Army Builder → Paint** for an individual roster unit, or **Database Editor → Units → Paint / Recolor** for a variant default. Both expose Paint and Recolor. These tools and the Model Editor's temporary Recolor share three numeric RGB fields (0–255), a six-digit HEX field and the palette. All show the same selected color. Out-of-range RGB values clamp when the field is committed. Reusable schemes still use **Save / export**, **Browse** and **Load**. **Apply to Unit** stores a durable appearance reference. Individual customization takes precedence over variant paint, and paint references stay bound to their model.

Ctrl+Z and Ctrl+Y undo and redo across paint, recolor and region steps. Mouse 4 and Mouse 5 provide the same commands. A continuous stroke is one step. Alignment and palette edits also participate. Saving a reusable file or exporting a template is an explicit file operation. Returning prompts before discarding unsaved work.

Both modes share the embedded scene, materials, brush, LODs and existing files. Paint schemes and region templates retain their original storage under `Application.persistentDataPath/MiniaturePaint`. Custom colors keep their existing player preference. Restore private prepared models through **Tools → AlphaStrike → Import prepared painting collection**.

## Tactical alpha visual coverage

The local BattleMech collection provides 136 prepared miniatures with three LODs. The optional [vehicle and infantry collection](Vehicle_Miniatures.md) augments the same picker and paint storage. IndustrialMechs, Battle Armor and unsupported silhouettes still use the existing placeholders when no compatible art is installed. Objective markers and cargo use the existing generic props.
