# Tactical menu and settings

Continue and Battle saves open the slot workflows. Skirmish and Sandbox open their separate Army Builder drafts. Scenarios lists the playable fixtures. Editors lists Map Editor, Scenario Editor and Database Editor. Army Builder, Unit Browser, Objectives, Roster and Log remain accessible.

- **Display** cycles supported resolutions and offers windowed or borderless fullscreen. Keep a preview within 15 seconds to save it. Revert or leave the display page to restore the committed mode. VSync and the frame limit use native Unity settings.
- **Visual** provides Performance, Balanced and Quality presets, plus independent URP MSAA, render scale, shadows, parallax, outlines and particles. The renderer uses a runtime pipeline copy when needed. UI stays on its existing screen-space canvas. Parallax Off retains albedo and normal maps. Outline and particle switches affect presentation.
- **Audio** stores master, music, SFX and interface levels and mute. Master applies immediately. The per-channel levels feed the Phase 6 audio system.
- **Camera** adjusts pan, rotation, zoom and mouse sensitivity. **Controls** documents the current shortcuts. **Gameplay** retains the existing rules, UI scale, animation speed, log and AI preferences.
- **Reset defaults** also previews the 1920×1080 borderless default. Confirm or revert the display change separately.

The version 1 settings record lives in PlayerPrefs. Existing UI scale, animation and detailed-log preferences remain available. Window focus recovery uses the existing Windows topmost release and gesture cleanup.
