# Tactical alpha validation

Phases 5G–6G cover tactical battle persistence, settings, workflow validation and audiovisual presentation. See [Battle Saves](Battle_Saves.md), [Tactical Settings](Tactical_Settings.md) and [Audio Assets](Audio_Assets.md) for individual workflows.

## Reproduce the final gate

Use the installed Unity Editor and Pipeline from the project root. Keep external sources and asset-inclusive builds local.

```powershell
unity command script recompile
unity command test run --mode all --async-tests true --timeout 600
unity command build run --target StandaloneWindows64 --output-path D:/UnityDev/AlphaStrike-Artifacts/Phase6G/AlphaStrike.exe --confirm true
```

Wait for each Pipeline operation before starting the next. The release player accepts these flags.

| Workload | Flags |
| --- | --- |
| 288 seeded battles | `-batchmode -nographics -alphastrike-batch <csv> -alphastrike-seed 6000` |
| 324 mission balance cases | `-batchmode -nographics -alphastrike-mission-balance <csv> -alphastrike-seed 6000` |
| Nine 24/48/80-unit simulation cases | `-batchmode -nographics -alphastrike-benchmark <csv> -alphastrike-seed 6000` |
| Three 24/48/80-unit render cases | `--benchmark-tactical-rendering -screen-fullscreen 1 -screen-width 1920 -screen-height 1080` |
| Large parallax showcase | `--static-terrain-showcase` |

The render benchmark measures the live camera and Atlas fixture. Simulation timing is reported separately. Availability of allocation counters depends on the player backend. Console output names missing counters explicitly.

Editor Play Mode reloads the scripting domain and scene so each session gets fresh static state and input lifecycles. Run leak diagnostics by launching the Editor with `-diag-job-temp-memory-leak-validation`, running the relevant workflow, and closing it normally so shutdown diagnostics are recorded. See [Battle Saves](Battle_Saves.md) for the isolated test profile.

Use Continue to resume a saved battle. A checkpoint on a safe boundary preserves the seed and resolved effects. Replaying the same actions should produce the same results. During combat, test audio routing from the Audio settings page, then use Alt+Tab and confirm focus and cursor recovery.

## Remaining tactical limitations

Retreat remains weighted toward the defender in automated checks. Difficulty search budgets are ordered, but matchup results vary by opponent, strategy and seed. No mission rules or scoring values changed during polish. Non-BattleMech visual proxies and generic objective props remain in use where dedicated art is unavailable. The original audio, miniature, portrait and terrain packages retain their own distribution restrictions.

Reports and captures are generated in `D:\UnityDev\Reports`.
