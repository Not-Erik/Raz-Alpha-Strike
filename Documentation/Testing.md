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

## Phase 2E.7 mixed-unit checklist

Use 1920×1080 and 80% HUD scale. The fixture actions below use prototype profiles. The existing Mixed ground scenario and Small Atlas map remain available. To compare resolution methods, choose the method in Menu before starting or restarting the scenario.

| Scenario | Manual acceptance check |
|---|---|
| Mixed ground, west and center | Compare tracked, wheeled, hover, Mech, infantry and battle armor routes around water, rough, woods and elevated banks. Check occupied destinations, ground transit, Jump and Sprint, facing, reach highlights, and the stationary VTOL altitude controls. |
| Mixed ground, elevated airlift | Load the infantry and jump-capable BA into VTL-LFT before the carrier moves. Fly on the boarding turn. On a later turn, air-drop BA, then land to unload infantry on a subsequent carrier move. Check capacity, legal contact and the no-same-turn-unload rule. Use the Omni carrier and nearby BA to check external mounting and emergency dismount. |
| Mixed ground, Combat | Toggle Standard, MAR and Dual-Factor in separate runs. Compare legal and blocked LOS, side arcs, terrain and target modifiers, FLK against flying and landed-this-turn craft, HT at a legal range, and weapon/spotter selection. Compare preview odds with the combat log and review prior and post-End critical, motive and heat values. |
| Mixed ground, artillery range | Use Long Tom and the marked nearby targets for inner/outer rings, scatter and friendly fire. Aim at (27,12) for delayed impact. Use the Forward TAG Observer on arrival to verify an Arrow IV homing shot. |
| Mixed air support scenario | Select the enemy VTOL Arrow IV Test Battery at (29,15). Inspect its cyan outline and six-hex Watchdog probe. In enemy Combat, aim at a distant ground point such as (5,6). Verify the delayed impact and the launch altitude modifier. Try a direct shot against an airborne unit and confirm the aim is restricted to a ground point. |
| HUD and controls | At 1080p/80%, inspect both unit-stat rows, effective modifiers, top-center confirmation, expanded log, contextual transport and electronic icons, and AoE/ECM overlays. Check Escape, right-click undo, mouse-wheel log scrolling and camera isolation. |

Run both complete project suites through Pipeline. Build StandaloneWindows64 to D:/UnityDev/AlphaStrike-Artifacts/Phase2E7/AlphaStrike.exe.

## Phase 2F.5 bridge and water acceptance

- **River crossing scenario** — Inspect the water at column 12, rows 2, 4, 5 and 7 (0″, 3″, 11″ and 16″). Check the common surface, color progression and the color clamp at 11″. Select the Atlas at (11, 7), cross using the deck on row 8. Compare shallow and deep underpasses and inspect the deep channel span on row 6.
- **Urban overpass scenario** — Use the entrances at (6, 7) and (10, 7) for the deck. Click an overpass hex and use the elevation-cycle button or the physical key left of 1 to compare the ground and deck routes when both are legal. Use the Foundry and Command post rooftops for the skybridge. Confirm that the deck does not block a shot across it, then target the structure and verify shared CF, collapse and the detailed log.
- Run the complete Edit and Play Mode suites through Pipeline. Build Windows x64 to `D:/UnityDev/AlphaStrike-Artifacts/Phase2F5/AlphaStrike.exe`.

## Street and bridge kit acceptance

Open **Menu > Scenarios > Street tiles scenario** to see all 13 variants and matching dead-end neighbors. Orbit to inspect the six edge directions and verify same-level joins. At (3, 12), check that the regular street still shows the dark water color and the underlying hex outline outside the road. Open **River crossing scenario** and **Urban overpass scenario** to inspect the cropped deck, straight ramps and rooftop links. Compare travel above and below the spans and collapse a bridge to confirm its deck and graded approaches disappear together. Build the local asset-inclusive player to `D:/UnityDev/AlphaStrike-Artifacts/Phase2F5-Streets/AlphaStrike.exe`.

Validation used native 1920×1080 gameplay-camera captures of the street catalog, river and overpass. In the fixed catalog view, the 55 street pieces added 55 draw calls and 9,429 submitted triangles. Three Pipeline samples measured median GPU frame time of 0.777 ms with streets and 0.755 ms with their renderers disabled. These are local Editor measurements. The asset-inclusive build is for local use while redistribution rights remain unverified.

## Dedicated street and bridge showcases

- **Menu > Scenarios > Street showcase** uses all 13 tiles and all six rotation increments. Compare intersections and matched dead-end connections over clear, woods, rough and water. Either Atlas can be moved through the sample area.
- **Menu > Scenarios > Water bridge showcase** has a level-1 branching deck and a level-2 crossing over a stepped waterbed with depths up to 16″. The Allied Atlas at (11, 5) can enter the branching deck. Use the hovercraft at (11, 9) to compare movement on the water surface.
- **Menu > Scenarios > Urban bridge showcase** has an overpass, the Foundry–Command post skybridge and the north elevated road over rough terrain. Use the BA beside the Foundry for roof access and the vehicles on the north approaches to test deck traversal. At (8, 6) the level-4 Upper crossing shares a hex with the level-2 overpass. The Atlas at (8, 8) can approach the upper deck. The existing fixture menu entries remain available separately.

## Urban movement and scenario navigation

From **Menu > Scenarios**, open Urban combat. Use Load (7) with the Allied Atlas at (5, 9) to enter the Warehouse at (7, 10). Compare the movement cost and CF loss, then use Unload (8) on its next activation to choose a legal exterior hex. Try a normal Ground or Jump selection on the Warehouse rooftop and confirm with Space. The unit stays selectable and the roof uses its actual elevation. Transport in the mixed fixture remains on the same hotkeys.

Open the water and urban bridge showcases and orbit at deck height. Check the two halves of each ramp meet at the same height, the straight road lines up with both neighboring hexes, and intersections stay on flat deck tiles. Cross a ramp with a ground unit and cycle to the lower surface where clearance permits. In the submenu, Back returns to the main menu.

At the default HUD scale, compare a unit with few abilities to one with enough abilities to overflow. The unit sheet and expanded log stay aligned. The ability viewport reserves three rows and scrolls without zooming the camera.

## Phase 2G UI checks

- **MAR split-fire scenario**. Hold through Movement and select MAR-TST-1 in Combat. Add MAR-NEAR and MAR-MID from the special action row. Reduce the primary allocation, increase the secondary, switch previews with Tab and check the secondary TN. Try a third target, then remove a target and replace it. Confirm with Attack (1) or Space and inspect both results in Menu → Log.
- **Mixed HUD review scenario**. Check the BSP purchase/ready handoff, inspect unit-specific stats for each unit type and verify the existing transport, probe, ECM and artillery controls. Inspect UI-REAR and check its available linked rear/forward and pilot controls. Compare compact and detailed log at the existing HUD scale.
- In a normal Standard battle verify that Multi-target is absent and single-target attack, Melee and the accepted movement controls still work.
