# Razgriz audio assets

The local V1 pack contains 56 sound effects, five combat tracks and two menu loops. Restore the combined archive with `Tools/Import-RazgrizAudio.ps1 -Archive <path>`. The script verifies every clip against its source manifest, keeps the original filenames and file bytes, and preserves the README, credits and license manifests. Re-running it reuses identical files and refuses to replace different local files.

Run **AlphaStrike → Register Razgriz Audio** in Unity. This creates `Assets/Audio/RazgrizAudioCatalog.asset` with direct clip references. Use the unique ID to resolve a specific take. For example, `sfx.combat.fire.laser_alt` shares the event ID `sfx.combat.fire.laser` with the primary take. The menu cues are `music.menu.i_knew_a_guy` and `music.menu.smooth_jazz`. IDs and clip categories are available on `GameAudioCatalog.Entries`.

| Category | Unity import settings |
| --- | --- |
| Short effects and movement loop candidates | PCM, decompress on load, preload |
| Combat tracks and menu loops | Streaming PCM, load in background, preload off |

Both profiles preserve the source sample rate and channels. Streaming PCM decodes the supplied MP3s without another lossy encode. Loop labels follow the supplied manifests. Audition seams and mix levels during Phase 6.

The audio files, generated catalog, source manifests and credit notices are kept together under the local-only `Assets/Audio` directory. The pack lists CC0 for effects and a mixture of CC BY 3.0, CC BY 4.0 and CC0 for music. The exact per-track attribution, source links and adaptation notes are in `Assets/Audio/Music/MUSIC_CREDITS.txt` and `SOURCES_AND_LICENSES.csv`. Phase 6 owns playback, events, mixing, controls, transitions and in-game credits.
