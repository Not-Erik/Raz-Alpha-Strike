# Model Editor and Miniature Painter

Assign **Tertiary** in Dev Regions with the same selection and brush tools as Primary and Secondary. Save the default template to use the region on that model in Army Builder and campaign Recolor. Tertiary has its own color and **Use base** option, shared by all LODs and miniature previews.

Tertiary appends region ID 7. Existing IDs 0–6 and mask pixels stay intact. Seven-color schemes load with Tertiary set to the base color, and paint-only schemes still load.

## Camouflage patterns

In Recolor, select Primary, Secondary or Tertiary and open **Patterns**. The picker replaces the Recolor panel in place, keeping the miniature visible and rotatable. **Close** restores the selected region and color controls. Search by name or faction, preview a tile, and set its scale, rotation and offsets. **Solid / None** removes the texture. A scale of 1 repeats the tile once per model span. **Link** copies the current region's pattern and placement into the group. Later changes apply to the group, and **Unlink** keeps the current placement as that region's starting point. Set each region's tint with the existing color palette. **Use base** clears that tint and shows the camouflage's original colors.

The pattern projects in normalized miniature space across UV islands and all LODs. Cockpit, Weapons, Mechanical components and Exhausts remain solid. Army Builder and campaign customization use the same scheme format. Version 3 saves pattern IDs, transforms and links. Older paint and recolor schemes load as before. **Save / export** and **Load** preserve settings through the existing PNG/JSON workflow. A missing local pattern falls back to the region tint or base color while retaining its saved ID.

Run `Tools/Import-MegaMek-Camo.ps1 -MekHQ <suite folder>` to populate the local pattern library. The importer preserves source filenames and copies the bundled asset license under `Application.persistentDataPath/MiniaturePaint/Patterns`. GIFs use their first frame in-game. Pattern **Credits** opens local attribution. The game and scheme exports reference the external originals by ID.

Run `Tools/Optimize-MegaMek-Camo.ps1` to create local, aspect-preserving 512-pixel model tiles and 144-pixel picker previews with periodic resampling and bounded edge sharpening. The original files and scheme IDs stay intact. The painter loads only visible thumbnails and active model tiles. The detailed model tiles share a 64 MiB residency budget, with originals used when a derivative is unavailable or the budget is full.

The pattern picker replaces Recolor in the same sidebar bounds. At 1080p each page shows five columns and six rows with full names on hover. Search, Credits, Solid, numeric transforms and region linking stay on the same page. The Model Editor hides the separate yaw controls while the picker is open and restores them on close.

## Batch region assignment

In an idle Editor with graphics enabled, run `MiniatureRegionBatch.Start(reportRoot, referenceFile)` through Pipeline `script eval` using a C# file. Keep the reference JSON local. Each model entry records its catalog ID, chassis, variant or sculpt designation, reference URLs, review notes and optional component selections. A selection records the component name, source URL, view (front 0, rear 1, right 2, left 3), existing region ID and a normalized top-left rectangle. A model with no confirmed selections receives Primary throughout.

The batch uses only Primary (1), Cockpit (3), Weapons (4) and the existing Mechanical components region (5, Machinery). Assign Cockpit to confirmed glazing, Weapons to confirmed weapon parts and Machinery to confirmed exposed mechanisms, vents, exhausts and jump jets. Secondary and Tertiary remain available for manual customization. The batch projects reviewed selections onto visible faces, rejects faces that extend beyond the selection, and leaves conflicting faces Primary. The existing LOD0 UV rasterizer supplies the mask for all three LODs.

Use the optional `allDepths` selection flag only for a confirmed Machinery component that occupies the selected silhouette through its depth, such as an isolated rotor blade.

Pass `false, 3, true` after the reference file to preview three models, or `true, 0, true` to refresh generated defaults. Refresh verifies the PNG and metadata fingerprints and requires that the model has no saved schemes. The batch backs up the paint store and preserves authored masks. Review uncertain models in the per-model TSV and front/rear/side diagnostic sheets. Reference images stay separate from the reports and build.

Battlefield visuals and shared miniature previews load the mask only when the applied scheme recolors a region. The painter still loads the full template for editing.

Open **Menu → Database Editor → Unit Models**. Select a model, inspect the live preview, and open **Model Editor**. The left sidebar contains Dev Regions and temporary Recolor. Pick Triangle, Surface or Whole, assign or remove regions, and manage template files. Saving a replacement default prompts for confirmation when a template or paint schemes already exist. Stable region IDs keep existing paint compatible.

Model yaw is at the bottom of the sidebar. The hex and amber marker show visual forward (+Z). Right-drag orbits the camera and the wheel zooms. Set yaw in 1° increments, use ±5°, or restore automatic alignment. **Save alignment** records a per-model angle across every LOD.

Use **Army Builder → Paint** for an individual roster unit, or **Database Editor → Units → Paint / Recolor** for a variant default. Both expose Paint and Recolor. These tools and the Model Editor's temporary Recolor share three numeric RGB fields (0–255), a six-digit HEX field and the palette. All show the same selected color. Out-of-range RGB values clamp when the field is committed. Reusable schemes still use **Save / export**, **Browse** and **Load**. **Apply to Unit** stores a durable appearance reference. Individual customization takes precedence over variant paint, and paint references stay bound to their model.

Ctrl+Z and Ctrl+Y undo and redo across paint, recolor and region steps. Mouse 4 and Mouse 5 provide the same commands. A continuous stroke is one step. Alignment and palette edits also participate. Saving a reusable file or exporting a template is an explicit file operation. Returning prompts before discarding unsaved work.

Both modes share the embedded scene, materials, brush, LODs and existing files. Paint schemes and region templates retain their original storage under `Application.persistentDataPath/MiniaturePaint`. Custom colors keep their existing player preference. Restore private prepared models through **Tools → AlphaStrike → Import prepared painting collection**.

## Tactical alpha visual coverage

The local BattleMech collection provides 136 prepared miniatures with three LODs. The optional [vehicle and infantry collection](Vehicle_Miniatures.md) augments the same picker and paint storage. IndustrialMechs share BattleMech sculpts and Battle Armor uses jump infantry. The tactical and preview renderers use installed models. A missing private collection leaves a bare base where no mesh is available. Objective markers and cargo use the existing generic props.

### Reviewed model assignments

The shared resolver reads the reviewed `GameplayMappings.json` alongside `PaintingChassis.json` in the private MechPaintingPilot resource folder. The original local mapping remains a fallback when the reviewed file is absent. The explicit `-mech-visual-map` option selects an external table. Individual choices, database overrides and installed models bound to saved paint take precedence over automatic selection. A saved scheme uses the UVs of its original sculpt even when the automatic choice changes. Choosing a different model suppresses incompatible paint while retaining the original scheme.

Rebuild the reviewed table offline after a catalog refresh. Use the original geometry mapping from `Tools/Map-MechGameplay.cjs`, the matching v3 catalog and the installed painter index. Stage the result outside Unity before replacing the private resource.

```powershell
node Tools/Review-MechMappings.cjs $geometryMap $mekBayV3 "$privateResources/PaintingChassis.json" "$stage/GameplayMappings.json"
```

An exact match identifies the chassis. Variants share the chassis sculpt unless a compatible alternate is available, such as the Catapult's PPC arms or the Locust's ballistic arms. Keep reviewed substitutes first. For remaining chassis, select an installed BattleMech by size, technology base, stance, role and tonnage in that order, with stable ID breaking ties. Keep the mappings and their audit private.

## BattleMech display scale

The total height from the bottom of the base to the top of the LOD0 model is 40.64 mm for Light, 43.18 mm for Medium, 45.72 mm for Heavy and 50.80 mm for Assault. The shared renderer subtracts the base height before uniformly scaling the model. It uses the existing chassis weight mapping and falls back to card Size when no mapping is available. Asset-only previews use exact chassis matches when available and default to Medium for unclassified models. Legacy BattleMech height and scale overrides stay on disk. Fixed class heights take precedence while model assignments, yaw and paint continue to apply.

The preview and battlefield bases use deep blue (#14283D) for Allied, deep red (#3D1418) for Enemy and graphite for neutral. The emissive front face shows tactical facing. Model Editor retains its stationary alignment guide. Open **Scenarios → Miniature Showcases → BattleMech scale showcase** to compare paired Locust, Hunchback, Timber Wolf and Atlas miniatures at the same camera zoom.
