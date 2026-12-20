# Miniature Painter

Open **Menu → Miniature Painter** in the game. **Change BattleMech** searches the local catalog by chassis or model. The asset-inclusive Windows build uses the full 136-model prepared collection. The painter loads meshes and textures when a chassis is selected and unloads unused assets when returning. The previous battlefield remains suspended while the painter is open.

The editor starts in Paint mode with the Surface brush. Drag over the miniature to paint, right-drag to orbit, and scroll to zoom. Ctrl+Z and Ctrl+Y undo and redo edits. Use the existing palette, custom colors, Dev Regions and Recolor controls for paint and region work.

**Save / export**, **Load**, and **Open files** use the same per-chassis PNG and JSON files as the standalone preview, under `Application.persistentDataPath/MiniaturePaint`. Region template import, export and defaults share that location. **Return to Main Menu** or Esc prompts before discarding unsaved paint, region mask or recolor changes on any edited chassis. Save the scheme and export the region template separately to keep both kinds of work.

For standalone development, open `Assets/Scenes/MechCelPreview.unity` in the Editor or start the Windows game with `-miniature-painting`. Restore private assets locally using **Tools → AlphaStrike → Import prepared painting collection** and select the prepared collection directory. Source meshes and generated private resources remain outside Git. The painter catalog is independent of the gameplay unit database.
