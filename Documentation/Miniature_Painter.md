# Miniature Painter

Open **Menu → Miniature Painter** in the game. **Change BattleMech** searches the local catalog by chassis or model. The asset-inclusive Windows build uses the full 136-model prepared collection. The painter loads meshes and textures when a chassis is selected and unloads unused assets when returning. The previous battlefield remains suspended while the painter is open.

The editor starts in Paint mode with the Surface brush. Drag over the miniature to paint, right-drag to orbit, and scroll to zoom. Ctrl+Z and Ctrl+Y undo and redo edits. Use the existing palette, custom colors, Dev Regions and Recolor controls for paint and region work.

**Save / export**, **Load**, and **Open files** use the existing per-chassis PNG and JSON files under `Application.persistentDataPath/MiniaturePaint`. Region template import, export and defaults share that location. Custom palette slots retain their existing player preference. **Return to Main Menu** or Esc prompts before discarding unsaved paint, region mask or recolor changes on any edited chassis. Save the scheme and export the region template separately to keep both kinds of work.

Develop and validate painting features through the main game menu. `Assets/Scenes/MechCelPreview.unity` is the embedded painter scene and also serves importer and rendering tests. Restore private assets locally using **Tools → AlphaStrike → Import prepared painting collection** and select the prepared collection directory. Source meshes and generated private resources remain outside Git.

Prepared models use +Z as visual forward. `MechPaintCatalog.Entry.VisualYaw` records per-sculpt corrections by stable chassis ID. The painter and tactical model resolver apply the same local rotation to all LODs. The painter opens looking toward the model's front. Orientation adjustments only affect the visual assembly, so saved UV-based paint and region data use their original asset IDs and resolutions.
