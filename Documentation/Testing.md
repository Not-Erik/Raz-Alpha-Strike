# Testing specification
Use pure C# unit tests for simulation, Unity EditMode/PlayMode for integration, and actual Windows/Android builds for platform validation. Record seed, data/mod versions, commands and results. No tests have been run on the uncreated game.
Tactical: map dimensions and coordinate round trips; six facings; terrain costs, pathfinding, LOS, stacking, range boundaries; initiative and simultaneous damage; each damage method with deterministic dice, exact probability and critical interactions; every SUA/optional rule with source-backed cases; no hidden information leaks; save/reload identical RNG and state.
Data: unique stable IDs, schema validation, source provenance, PV skill bracket boundaries, year/faction eligibility, Sandbox bypass, mod conflicts. AI: legal actions only, objective completion, no stat/dice bonuses, identical visibility, seeded headless batches and difficulty comparisons. Maps: reproducible seeds, required/excluded features, valid deployments/objectives, editor undo/redo, import/export round trip.
Campaign acceptance tests derive from [Campaign Rules](Campaign_Rules.md). Verify deployment, economy and salvage, negotiation and track outcomes, reputation, military careers, personnel, recovery and debt. Keep open design questions out of expected results until approved.
UI: phone landscape, 48 dp targets, tag wrapping, TMM adjacent to damage, critical counts/icons, card hidden when deselected, colorblind base colors, gesture conflicts, preview/cancel. Art: silhouettes, LOD, procedural paint stable on movement, no rig/firing animation, effects optional. Performance: 816 hexes, representative Scale3 forces, 30/60 FPS targets, memory and thermal checks; report device/settings. Mods: reject traversal, invalid schema, missing dependencies, cycles and incompatible versions; deterministic load order; save missing-mod warning. Release gate: license inventory, no private PDFs, no unauthorized assets, clean build, documented known issues.

## Phase 1A checks

Run the BattlefieldTests Edit Mode fixture via the development guide. It covers six neighbors and opposite directions, axial/offset/plane conversion, distance, rectangular boundary rejection, exact counts, terrain variety and deterministic elevations. The Play Mode smoke check exercised all three map button callbacks, counted active columns, and verified the orthographic camera and input module. The Game view capture verifies initial layout.

## Phase 1B checks

Run the AlphaStrike.Battlefield Edit Mode filter for eight cases. Unit coverage includes occupied and out-of-bounds rejection, invalid facing, all six facing values and local selection ownership. In Play Mode, check all map buttons, both test units, selection and the unit card, and focus. The Pipeline smoke checked screen-ray picking and invoked the selection handler twice to validate focus. Touch gestures still need device testing.

For the benchmark, restore the private meshes and start Battlefield Play Mode with Game view visible. Run the following through Pipeline and wait for four ATLAS_RESULT console records.

```powershell
unity command script eval --code 'AlphaStrike.Battlefield.AtlasBenchmark.RunInPlayMode();'
```

The fixed 48 x 17 map uses one framing, four counts, 1.5 seconds of warm-up and 3 seconds of sampling per count. VSync is disabled and Application.targetFrameRate is uncapped during sampling. FPS and frame time are game-loop averages. UnityStats measures the whole Editor Game view, including terrain and HUD. The number of boxes inside the camera frustum is checked separately. These measurements are specific to this Editor configuration.

## Phase 1C checks

The Edit Mode filter exercises table costs and water/elevation combinations, minimum movement and slope limits, deterministic cheapest paths, occupancy, backtracking, allowance restoration, cancellation, stationary facing, stale plans and confirmation. The Play Mode filter loads the Battlefield and checks the reachable mesh, dashed preview geometry, translucent ghost, waypoint bar, undo and cancel buttons, facing snap, and deferred scene/roster updates. Regressions compare the 8- and 12-inch starting footprints and check the reachable marks, hold dead zone, mismatched release, UI release and capture cancellation. The development guide lists both Pipeline commands and how to retrieve the asynchronous Play Mode result.

## Phase 1D checks

Use the Phase 1D development guide commands for the full Edit and Play Mode suites. Added checks for bidirectional level-two steps, two successive climbs/descents, woods/rough/water costs, returning to origin, last-edge default facing, and confirmation without a drag. UI checks cover binding and selection, roster focus, actual move logging, pointer blocking, 48-unit controls, armor/structure capacities of 20, 40 and 96 or higher, shutdown display and open-ended versus terminal critical counters. The playtest regression uses the Battlefield scene's actual terrain and shared screen-space picking and release path. It tests default route exhaustion, a normal 12-inch Standard-map move to level 2, and movement from level 1 to 2 and back via the test starts. The name control is checked for mouse-only hover styling and click-through to details. HUD tests also check the compact readout, gradient segments and invisible hit targets.

## Phase 2A regressions

The battlefield suite checks initiative ties, seeded replay, changing unequal quotas, skipped activations, out-of-phase and wrong-side actions, stale plans, combat side order and deferred End effects. The scene test drives both teams through the turn controls and rolls the next turn. Movement and HUD scene regressions first roll initiative.

## Phase 2B regressions

The battlefield suite checks clear and obstructed LOS, border choice, directional cover and woods, water, building targets, arc and range edges, committed movement modifiers, illegal phases and targets, and exact 2d6 odds. The scene regression selects a target through the board and checks the preview and line without mutating damage state.

### Phase 2B acceptance regressions

The Small scene checks clear, covered TN 7 and blocked lanes, distinct target colors, target cycling, illegal and repeated declarations, a pointer skip and preserved armor. Elevation tests assert the shared world scale and a real scene move to level 3. Turn tests cover automatic initiative on setup and the next turn. Border LOS checks cover independent defender choices on successive edges.

## Phase 2B.1 regressions

Covers optional Sprint and its attack gate, Jump height/distance/occupancy/depth/facing, committed movement modifiers, numbered action eligibility, animation input lock, segment rotation, base parenting and Instant facing. The full battlefield suites retain the prior movement and combat preview regressions.

Phase 2B.1 controls regressions cover automatic player/side handoff, manual unit overrides, acting-unit cycling, target reset, layout/menu access, and committing locked and aimed movement with Space without a second release commit.
