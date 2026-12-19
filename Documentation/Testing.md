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

The phase icon passes the acting side’s remaining optional Movement or Combat actions. In Movement, pass one side and let the opposing side complete an individual activation. When initiative returns to the passed side, its holds continue in quota order. Verify the other side’s units still have their actions, completed moves are retained, and a mandatory withdrawal with a legal route still needs an order. Shift+Space remains an individual skip.

For Windows focus testing, use the normal shortcut with a second application open. Switch away with Alt+Tab, confirm the other app is visible and the pointer can leave the game, then switch back and use the HUD. Test during a captured drag or facing gesture to check that a stale release does not commit an action. Window activation and screenshot helpers should leave the player’s Z order under Windows control. [Windows Z-order behavior](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos)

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

## Phase 2H manual acceptance

Use the Phase 2H Windows player. Leave the detailed combat log enabled for the first pass and compare compact mode at the end. In the Mixed HUD review, complete BSP purchases or click Ready for both sides. Use Instant for rule checking and normal animation for the HUD pass.

| Check | Manual sequence and expected result |
| --- | --- |
| Battle setup and sequencing | Start a mixed battle, confirm both setup sides, and play through two turns. Check the initiative totals, acting-side order, end steps and a fight with unequal eligible counts. A missed, skipped or invalid declaration must leave eligibility consistent. |
| Ground role and clearance | Compare Atlas, IndustrialMech, wheeled, tracked and hover movement on woods, rough, banks and water. Try a blocked hex, an occupied endpoint, a legal pass-through and minimum movement. Confirm a route with waypoints and cancel another. |
| AMP | In Mixed HUD review, move UI-AMP at (5,5) into (6,5), then across deep water at (8,5). Check four movement inches into each wet cell and a flat surface-height path. Compare the unsealed tracked vehicle and hover vehicle. Try a two-level bank approach. |
| Jump, Sprint and VTOL | Jump to a legal landing within MV, try an occupied landing, then Sprint and check the attack lockout. In Mixed ground, verify vertical-only Hold, takeoff, terrain clearance, landing, bad-terrain crash and FLK against a VTOL that landed after flying. |
| Infantry and transport | Use BA and conventional infantry, check no directional facing requirement, then compare AM contact and hit-the-deck/dig-in. Load IT, reach capacity, compare internal and exterior mounting, and dismount after carrier movement at half MV. Destroy a loaded carrier and inspect the occupant results. |
| Structures, bridge and LOS | In Urban combat use Load on the infantry at (5,10) to enter the Warehouse at (7,10) and verify it occupies the highest interior floor. Attempt a second entry on the other footprint cell, then Unload in a later activation. Compare equal and unequal absolute floor levels across adjacent interiors with the BuildingTests cases. In bridge scenarios check ground/deck and ordinary rooftop options, low clearance, CF damage and collapse. Target across a shared hex edge, through woods and over a hill, and compare front/rear/vertex previews. |
| Physical and heat | Confirm destination-first Charge and DFA, compare required contact, damage and self-damage, then test MEL and AM. Fire OV, then compare heat cooling with and without weapon fire. Check movement and weapon readouts after critical hits. |
| Standard, MAR and Dual-Factor | Repeat the same shot under all settings and verify dice and damage in detailed history. In the MAR fixture, allocate two ranges, switch target previews, reduce allocation, remove a target and commit. Check secondary TN and that both records appear once. Compare 0*, natural 12, HT and FLK and one single-roll physical attack. |
| Electronics and supplemental fire | Toggle ECM/ECCM in End, inspect the cyan boundary and C3 range benefit, then test probe gating, IF spotting, TAG and Narc alongside a weapon attack. |
| Arrow IV timing | In Mixed ground, the Arrow IV launcher starts at (5,15). Aim homing at (23,6) or (26,5) for 36 or 42 inches and at (27,4) for 44 inches. Check same-turn versus next-turn preview. Use a correctly faced friendly TAG observer in the arrival turn. Test failed TAG, multiple valid TAG targets and a prior-turn-only TAG. |
| Artillery impact | Compare conventional Arrow IV or Long Tom miss margin with the logged scatter. A 3-point miss scatters three hexes, or one hex for a cannon with the approved odd-inch rounding. Check artillery from a hot Mech, vertical ring changes and a loaded transport near impact. |
| SPA, ammunition and BSP | In their dedicated fixtures, compare Human TRO, Swordsman and passive SPA effects, fit/disable alternate ammunition, and confirm its roll designations. Buy support, place a minefield, resolve a strike, artillery and Air Cover, and compare submerged immunity and the independent BSP elevation rule. |
| Environment and optional rules | Run Storm, Low gravity, Urban fire and Optional rules scenarios. Inspect TN, smoke/fire, minefield effects, expanded range, hull down, fieldworks and extreme-depth checks. Confirm the next-battle toggles work in a fresh battle. |
| UI and detailed log | Check effective values, disabled actions and hotkeys, ammo and pilot selectors, overlays and split markers. At 1080p, check HUD scale, tooltips and scrolling. Compare detailed modifier sources, actual dice, hit/miss, damage, criticals, heat and supported interactions to the corresponding on-screen previews. |

## Phase 2H.1 manual acceptance

Open Menu → Scenarios → **Pavement, heat, stealth and UMU**.

- Select the tracked test tank at (3,4). A route up the paved lane reaches (3,9) at 10″ with its 8″ rating and the +2″ bonus. Check that the same extra movement cannot end off pavement, that a mixed waypoint removes the extension, and that undo restores the available road allowance. Try a bridge deck in the bridge fixture.
- Select the UMU squad at (7,4) and enter water at (8,4) with Ground. Confirm the activation stops at shore. On its next activation choose Swim and cycle the elevation button or apostrophe key. Aim for a destination at depth 2″ one hex away and verify the 6″ cost. Try a level below the bed. Surface near the bank and use Ground to leave on a later activation.
- Select STL-TST in End. Toggle stealth and deliberately overheat once. Confirm the card and log changes, that Angel ECCM alone is active with stealth on, and that the next-turn button preserves the choice. Compare a Medium-range weapon preview before and after the toggle. Use repeat turns to check that deliberate heat must be chosen again.
- In Menu, disable each rules toggle before starting a fresh scenario. Verify a disabled road allowance and the absence of the corresponding End control. Check ordinary movement and the Phase 2H regression fixture.

## Phase 2H.2 manual checks

1. Open Menu → Scenarios → Combat reactions. Repeat with Standard, MAR and Dual-Factor using the game setting before selecting the scenario. Hold movement and fire the LRM-equipped unit at PNT-RX. Finish the acting side. The defender can pass, spend one or intercept with two. Check that interception logs no roll and that budget refreshes on the next turn. Try a second attack after the budget is spent.
2. Pass PNT, then try the RAMS escort after a hit. Compare a turn spent protecting a friend with a turn defending its own front. Watch for one whole-attack reroll on eligible Lucky and Float results. In Dual-Factor, compare the shared pilot and per-point dice in the detailed log before and after Weapon Specialist.
3. In Combat reactions, aim Arrow IV at PNT-RX directly, then at the same hex without selecting the unit. Check that only the direct declaration prompts the target. Repeat with successful TAG and an arriving homing round.
4. In the alternate ammunition scenario, compare tracked Tracer modes against normal fire at dusk. Confirm that artillery illumination shows its footprint without any unit or structural damage and that the target's darkness term disappears while illuminated. Inspect partial Inferno conversion and magnetic-pulse point details in the log.
5. In MAR split fire, allocate different ranges and inspect legal IF, TUR and applicable alternate ammunition modes. Edit shared reservations and OV, then confirm once. Use the pilot ability fixture for Standard Multi-Tasker and try two attacks against the same target.

### Swarm manual checks

Open Menu → Scenarios → Ammunition test scenario. Select Swarm Test or Swarm-I Test and cycle to the matching full-weapon or LRM mode against a target with nearby units. The detailed panel should show a primary attack and a separate conditional redirect chance. Compare Standard, MAR and Dual-Factor by restarting with each resolution setting. Inspect the log for the original hits, the random candidate order, fresh point dice and reused Dual-Factor pilot die. Bring a friendly inside the two-inch neighborhood to compare Swarm with Swarm-I. Check that one point produces only one terminal hit, cover impact or interception.

## Phase 2H.3 manual acceptance

1. Open Menu → Scenarios → Terrain, retreat and command. Verify the Allied Berserkers choice comes before initiative, and compare the command modifier and effective target movement after enabling it. If the enemy loses initiative, exercise its Tactical Genius prompt. Verify the replacement stands and no second prompt is offered during the same initiative.
2. Select RET-TST. Confirm the planned detour to low-row home while preserving legal facing. Attempt an unrelated endpoint or Hold before departure. Continue until the unit exits alive. Check commander/crew state and the withdrawal log. Use the optional toggles in a fresh battle to compare.
3. Move SKID-TST through pavement, solid ice, thin ice and mud. Compare ground versus Sprint. Review skill/TMM, collision, damage and the actual endpoint. Try a jump landing on thin ice or magma crust. Observe conversion and the exposed water bed. Test swamp bogging, a follow-up escape, quicksand sinking and rapids displacement.
4. Compare Light, Heavy and Ultra-Heavy vegetation lanes and a mixed lane at different elevations. Check the inspector and actual LOS. Use CMD-TST's ENG option from a woods hex to spend its attack on TF. Compare the fire tick and TRN Fieldworks where equipped.
5. Apply damage to MOR-TST to cross half its armor and structure. Check the individual morale source terms, route and later recovery. Try an indirect declaration with a routed spotter. Verify eligible direct fire remains available. Compare commander and infantry recovery LOS as units leave the battlefield.

## Phase 3A import verification

Run the offline workflow in [Unit_Database.md](Unit_Database.md) twice against the same archive. The second run verifies identical catalog and audit bytes. Inspect the audit's total, unlocked and locked counts, missing fields and lock reasons. Repeat with a policy using a later cutoff and confirm that the catalog hash stays the same and implementations stay locked where unsupported. The Play Mode fixture uses synthetic cards to test policy changes, unsupported types, unknown years, shared models, distinct UUIDs, roster placement, movement and invalid data. Run both AlphaStrike.Battlefield suites and smoke-test the existing Battlefield scene in the standalone build.

## Phase 3B catalog scenarios

Reimport schema v3 and review the historical evidence and simulation lock counts in the policy audit. Run the full Edit and Play Mode suites through Pipeline. Launch the Phase 3B player with the private catalog path and enter both catalog scenarios from Menu > Scenarios. Check the unit cards, movement and attack previews on the six imported pieces. The unrestricted lineup includes a later design. Launch without a catalog to exercise the original authored scenarios. See [Unit_Database.md](Unit_Database.md).

## Phase 3C browser checks

Open the Unit Browser from the desktop build. Search for Atlas or a designation, expand the chassis, then select a variant. Combine a native era and faction with PV, movement and SUA filters. Toggle Show Locked to review the reason on a locked card, sort by PV and reset. Scroll an expanded set of variants to verify row reuse. Confirm the details retain 0* damage, metadata and a preview model. Press Escape or Back to return to the menu, then resume the battlefield. Launch without the catalog to check the empty state.

## Phase 3D army builder checks

Open Menu > Army Builder with the private catalog. Pick historical factions and use the browser to build both sides. Add, duplicate and replace an entry, then remove it. Change Skill and confirm the adjusted PV and remaining allowance. Assign a compatible SPA, commander and SCA, then reserve BSP separately. Try an over-budget force and switch the year to invalidate a historical selection. In sandbox, add an otherwise compatible post-cutoff unit and verify that an implementation-locked unit still cannot be added. Launch and verify the roster, support setup and normally seeded first turn. See [Army Builder](Army_Builder.md).

## Phase 3E pilot customization

- Open **Menu > Army Builder**, add a unit per side and select a roster entry. Open **Edit pilot**, type a name and callsign, change portrait parts/colors and check that Random name, callsign & portrait leaves Skill, training and command settings intact.
- Try an oval face with a full beard and swept hair with a headset. Only compatible variants should be selectable. If a previously selected dependent variant becomes incompatible, the preview should fall back immediately.
- Choose Skill 3 and a permitted SPA. Confirm Combat PV and SPA allowance separately. Try an over-limit SPA or Jumping Jack on a unit without Jump MV and verify Apply leaves the draft unchanged.
- Assign a commander and select an SCA. Check that Tactical Genius requires that officer role and that command selections respect the force's average Skill.
- Cancel one edit, apply another, duplicate and replace a roster entry, then start battle. Verify the portrait and identity on the unit card and the expanded unit details. Restart and verify the customization remains associated with the deployed pilot.

## Phase 3F army persistence

- Create an army from **Menu > Army Builder > Army library**. Draft units, set restrictions and add a customized pilot, valid ammunition, command ability and BSP. Save and verify the library entry after restarting the player.
- Rename it and confirm the old roster entry and pilot IDs remain. Duplicate it and confirm the copy has a new army, roster entry and pilot IDs. Load the two forces into opposite sides and start a legal battle. Verify Skill, loadout, command and support setup. Restart the battle and verify it reuses that launch snapshot.
- Export a saved army to a new absolute JSON path and import the file. Confirm an existing export cannot be overwritten. Try an unreadable or unsupported-version file and confirm the source stays intact.
- Edit a copy of an export to reference an unavailable variant. Import and load it. The labeled unit and pilot must remain visible, with PV shown as unavailable when the profile cannot be priced. Launch must remain blocked until the problem is repaired or the row is explicitly removed.
- Delete a disposable library entry, confirm the prompt and verify it moved to `Armies/Trash`. When two drafts edit the same saved army, the earlier save must prevent the stale copy from overwriting it.
