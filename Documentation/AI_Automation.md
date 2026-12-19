# Phase 4F AI difficulty and automated battles

Army Builder → **Battle control** sets playback, the difficulty of each force, the starting unsigned seed, and the number of headless runs. Normal is the default. Manual honors the existing opponent movement and combat switches and uses the configured REDFOR difficulty. Visual runs both forces at 1×. Accelerated runs both at 4×. Both preserve camera controls. The battle menu provides Pause, Resume and Terminate. Opening a menu also suspends the next visual AI decision. Headless runs the drafted forces on a worker thread and uses one seed per battle, incrementing from the configured seed. Terminating a batch stops after the current simulation command and writes the partial result. The next battle uses the next seed only if it starts.

Difficulty changes search depth, number of legal firing modes and OV levels considered, objective candidate and detour budgets, and the utility cost of risk. Pilot personalities still affect choices independently.

| Preset | Search budget multiplier | Risk multiplier | Weapon alternatives per target | OV limit when evaluating |
| --- | ---: | ---: | ---: | --- |
| Easy | 0.55 | 0.72 | 2 | 1 |
| Normal | 1.00 | 1.00 | All legal | Legal maximum |
| Hard | 1.45 | 1.13 | All legal | Legal maximum |
| Expert | 1.90 | 1.24 | All legal | Legal maximum |

Budgets are bounded per policy and do not change legality, dice, or perception. Both playback modes and headless share force deployment, `BattleTurn`, and the same policy driver. The driver advances through the authoritative initiative, movement, declarations, simultaneous combat, and End steps. Prefilled support is honored. Optional reroll prompts are declined in automation. Decisions use visible mission state, committed attack estimates and deterministic tie-breaking. Scan and extraction permissions come from the simulation. The policy uses no look-ahead dice. Mission rules and sources are documented in [Mission Framework](Mission_Framework.md).

## Native Windows batch runner

From PowerShell in the Phase 4F build directory. Point the output paths at an existing reports directory or a writable destination.

```powershell
Start-Process .\AlphaStrike.exe -Wait -PassThru -ArgumentList '-batchmode -nographics -alphastrike-batch "D:\UnityDev\Reports\AlphaStrike_Phase4F_Battles.csv" -alphastrike-seed 6000'
Start-Process .\AlphaStrike.exe -Wait -PassThru -ArgumentList '-batchmode -nographics -alphastrike-benchmark "D:\UnityDev\Reports\AlphaStrike_Phase4F_Benchmarks.csv" -alphastrike-seed 6000'
```

The suite runs all 18 mission templates and variants with all 16 ordered preset pairings. It rotates attacker sides, three terrains and all three resolution methods. The benchmark runs 24, 48 and 80 total units on each terrain for three turns. Exit code 1 flags an incomplete or rejected-command suite case. Exit code 2 indicates an invalid invocation or export failure.

Runs create a result CSV and a matching `_performance.csv`. Result columns include victory/draw, turns, both sides' VP, completed objectives, casualties, extractions, surviving adjusted PV, rejected commands, ineffective rounds, positional reversals and a deterministic final-state fingerprint. Performance columns include decision/phase-step time, movement, combat, objective assignment, LOS and support timings, p50/p90/p95/p99/max, and allocated bytes. Operation intervals overlap. Peak managed memory is sampled across the process. The allocation column is empty on runtimes that do not expose the managed per-thread counter. A skirmish can stop after six repeated ineffective rounds or after 30 rounds. Objective missions normally keep their official deadlines and report ineffective play separately. Commands that cannot make legal progress stop with a diagnostic status. Exports go to the workstation Reports directory when present or the player's persistent data directory otherwise.

LOS caching is bounded and lives only within a read-only evaluation on the current map. There is no carry-over across authoritative actions. Exact odds use thread-local scratch distributions. Mission assignment scratch tables are reused while preserving deterministic traversal. Headless avoids scene and rendering work. Visual playback uses no more than one AI command in a rendered frame and waits for movement animation before continuing.
