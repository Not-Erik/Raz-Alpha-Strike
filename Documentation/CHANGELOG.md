# Changelog

## 2026-12-25 - Miniature assignments

Reviewed the private automatic model tables across the full catalog. Added variant sculpt selection, screened substitutes for compatible silhouettes and movement, and preserved model-bound paint across changes to automatic assignments. Database and campaign previews use the same resolution as deployed units. Unsupported matches retain their existing fallback.

## 2026-12-25 - Strategic map responsiveness

Fixed a destroyed selection that interrupted the map update after dismissing a popup. Scrollbar clicks stay inside the picker. Accelerated catalog loading, moved campaign preparation off the main thread and cached dated markers, discovery and hiring data. Added loading errors and preserved the return to contract settlement during asynchronous map opening.

## 2026-12-25 - Campaign hiring coverage

Added deterministic C-rated offices to eligible territories without a qualifying hall, with dated capital preference and a public hiring suspension for the Draconis Combine. Dated Federated Commonwealth equipment queries use eligible parent listings when the entire native era list is missing. Preserved source records and the save format.

## 2026-12-24 - Campaign acceptance fixes

Military starts prefer stations with a reachable opponent for Orders. Shared faction IDs display their catalog names. Equipment search accepts full designations, refit choices respect local eligibility and the painter returns to Units. Campaign rows reflow with UI scale. Mission preparation and timing forecasts now use the same PV as scoring for unpriced scenario reinforcements.

## 2026-12-24 - Campaign finances and faction standing

Added a monthly cash forecast with expandable maintenance and transaction history, separate mercenary loan reviews and military requisition status. Factions now shows historical standing, local emblems and the effects of reputation on markets, contracts and credit. The forecast uses the settlement projection without changing save formats or economic rules.

## 2026-12-22 - BattleMech miniature heights and team bases

Fixed total heights for the four BattleMech classes across the battlefield and previews. Added a paired BLUFOR/REDFOR scale showcase. Dark team colors on the beveled bases complement the existing emissive front face, which now serves as the tactical facing marker.

## 2026-12-22 - Tutorials

Added the tutorial library, isolated lesson progress, real tactical and Army Builder practice, guided sessions for every registered mission, and contextual help. Campaign, strategic and editor workflows have illustrated reference lessons.

## 2026-12-21 - Battlefield Support cards and miniature bases

Added scrollable support cards with per-option purchases, refunds, quantities and effect tooltips. Tactical miniatures and previews share a slightly thicker beveled base with one forward-facing team-color glow.

## 2026-12-21 - Main menu consolidation and tactical layout

Grouped Custom Battle, saved games, editors and searchable scenarios in the main menu. Moved mission details to Objectives and stacked terrain and Battlefield Support controls on the left.

## 2026-12-21 - Strategic Map readability and loading

Moved map options into the sidebar and added a galactic overview, larger system markers, measured label spacing and a dark loading state. Reopen the atlas with cached data, routing and dated political geometry.

## 2026-12-21 - Startup menu and Recolor navigation

Added the fullscreen startup menu, newest-valid-save continuation, focused battle and editor commands, and a five-column pattern picker with full-name tooltips.

## 2026-12-21 - Phase 8.1 historical audit

Expanded dated historical events and corrected named references against the external atlas. FedCom Civil War
fronts can begin where documented opposing troops were already stationed. Replacement PV still needs a legal
supply route. Recognized documented regional seats, reduced defensive replacement in Border Disputes, and
added future historical events to existing saves without replaying settled events.

## 2026-12-21 - Phase 8 strategic simulation

Added strategic economies, conserved military PV, 30-LY logistics, border disputes, War Pools, dated historical
events, and campaign track contributions. The strategic HQ now displays live territorial outcomes, military overlays,
faction accounts and news. Systems, factions and historical events have local Database Editor overrides. Recorded
deterministic multi-decade benchmarks and revised the provisional reinforcement and dispute settings.

## 2026-12-21 - Phase 7H.1 campaign battle follow-up

Added legal predeployment hex relocation, temporary-hire repair, healing and same-type replacement settlement, and confirmed employer procurement with three rolls for complication 15. Manual battles and headless resolution share campaign Edge reactions and persistent sortie budgets.

## 2026-12-21 - Phase 7H campaign battles

Connected signed contract tracks to generated tactical missions, campaign checkpoints, manual play and headless AI. Stable results settle equipment, personnel, training, pay and salvage evidence once. Natural Command Rights rolls of 10–12 start at Independent before modifiers.

## 2026-12-21 - Phase 7G campaign contracts

Added regional contract boards, negotiation, committed rosters, monthly pay and tracks, temporary-hire quotes, support claims and employer standing. Prepared deployments and deterministic tactical result settlement are exposed to Phase 7H.

## 2026-12-20 - Phase 7F campaign Workshop

Added campaign repair and recovery orders, ammunition status and reloads, Omni reconfiguration and conventional refits. Workshop costs and availability use the same atomic monthly ledger as personnel recovery and upkeep. The painter alignment regression verifies factory yaw and the saved per-model override.

## 2026-12-20 - Phase 7E campaign personnel

Added a personnel roster, crew specialties, assignments, paid training and treatment. Added deterministic track settlement, Edge budgets and explicit temporary-hire quotes for campaign battle integration.

## 2026-12-20 - Phase 7D campaign economy

Added EPV-based procurement, recruitment, resale and maintenance, seeded planetary markets, faction requisitions, and separate Warchest Debt and voluntary loans. Market and Finances use revision-guarded campaign transaction previews.

## 2026-12-20 - Phase 7C campaign creation

Added a Campaign menu, historically validated opening choices, a shared Army Builder starting roster and durable company creation. Saved campaigns open in the strategic atlas at their saved system and month.

## 2026-12-20 - Phase 7B campaign calendar

Added versioned local campaign saves, deterministic monthly previews, revision-guarded confirmation, concurrent activity scheduling, integer C-Bill postings and monthly travel. Recorded the approved later campaign phases in the authoritative specification.

## 2026-12-20 - Private vehicle and infantry miniatures

Extended the three-LOD painting pipeline, cosmetic database mappings and scenario object catalog to support the supplied private vehicle and infantry packs. Added a playable model showcase and retained the existing BattleMech mappings.

## 2026-12-20 - Phase 7A.5 political atlas

Adopted the Terra-centered 10 LY layout and continuous, bounded political territories. Cached native atlas meshes, a dedicated camera and pooled labels replace per-frame UGUI geometry updates.

## 2026-12-20 - Phase 7A strategic atlas

Added offline MekHQ conversion, the Terra-centered historical hexmap, exact-coordinate 30 LY route planning, transportation estimates and local system/faction overrides. Restricted datasets load externally and do not ship with the player.

## 2026-12-20 - Phase 6G tactical alpha validation

Added reproducible 24/48/80-unit rendering measurements and preserved the unit heat emission shader variant in builds. Ran the full tactical validation gate.

## 2026-12-20 - Phase 6F interface refinement

Settings values use readable Roboto TMP text. Step controls disable independently at their valid limits. Existing tactical and editor layouts are retained.

## 2026-12-20 - Phase 6E miniature and portrait audit

Stale model assignments on non-BattleMechs now fall back to the correct unit proxy in combat. Verified prepared LODs, paint and portrait coverage.

## 2026-12-20 - Phase 6D terrain and structure presentation

Keep a continuous terrain foundation after deeper live tile updates. Route CF visuals and sounds through the existing structure view subscriptions.

## 2026-12-20 - Phase 6C combat and movement feedback

Added pooled weapon trails and structural effects. Unit impacts follow allocated damage. Terrain tints movement dust and splashes.

## 2026-12-20 - Phase 6B soundtrack and mixer

Added native mixer routing, persistent channel levels and mutes, seamless menu loops and shuffled combat tracks with configurable crossfades. Included the packaged music credits.

## 2026-12-20 - Phase 6A tactical sound effects

Connected the local audio catalog to confirmed battle, movement and interface events. Added bounded spatial playback without using combat RNG.

## 2026-12-20 - Phase 5I tactical alpha audit

AI can give up a legal attack to scan a known objective when the assigned scout cannot. Battle saves no longer expose an old battlefield after a headless run and report missing visual substitutes in the log.

## 2026-12-20 - Phase 5H main menu and settings

Grouped editors, gameplay and settings, and added persistent display, audio and camera controls. Display previews revert unless confirmed.

## 2026-12-20 - Phase 5G battle saves

Added versioned battle checkpoints, named slots, a rolling autosave and Continue. Preserve committed simulation state, reserve deployment, AI progress and dice streams across load.

## 2026-12-20 - Phases 5E and 5F battle setup

Added separate Skirmish and Sandbox workflows in Army Builder, seed-based Quick Battle, independently configurable Sandbox restrictions, saved setups and mission results navigation. Sandbox can hand its setup to the Scenario Editor for authored objectives and deployment.

## 2026-12-20 - Phase 5D scenario editor validation

Added mission-aware generation, blank maps, stable saved-map references, undoable map replacement, Database Editor round trips and validation for impossible unit counts. Renumbered the roadmap after Phase 6 and retained the Retreat balance baseline.

## 2026-12-20 - Phase 5C.2 editor UI and history

Replaced database JSON editing with forms, split catalog and technical model tools, and rebuilt both miniature sidebars. Added shared undo/redo for authoring and roster customization. See [Database Editor](Database_Editor.md) and [Miniature Painter](Miniature_Painter.md).

## 2026-12-20 - Phase 5C.1 database editor and miniature tools

Added local database overrides, model assignment and per-model alignment. Moved developer regions to the Database Editor and individual painting to Army Builder. Existing model IDs, palettes, regions, paint files and army saves are preserved. See [Database Editor](Database_Editor.md).

## 2026-12-19 - Prepared BattleMech orientation

Corrected seven reversed sculpts in the shared visual resolver and made the painter open from the front. Retired the separate painter launch path. Painting continues through the main game menu using the existing paint, palette and region data.

## 2026-12-19 - Miniature Painter integration

Open the existing Miniature Painter from the main menu. The searchable catalog loads one chassis at a time. Returning releases the painter and resumes the previous battlefield, with a prompt for unsaved schemes or region edits. See [Miniature Painter](Miniature_Painter.md).

## 2026-12-19 - Phase 5D scenario editor

Added named scenario drafts, logical map and force references, authored deployment and extraction markers, editable objectives and direct playtesting. Scenario and terrain modes share the fixed editor sidebar. See [Scenario Editor](Scenario_Editor.md).

## 2026-12-19 - Phase 5C mission integration and balance

Added Army Builder mission briefings, deployment and extraction previews, role-aware force generation, custom-map objective placement and structured battle results. Corrected chase starting-force accounting, added an unopposed objective timing forecast and a seeded mission balance suite. See [Mission Framework](Mission_Framework.md#phase-5c-map-integration).

## 2026-12-19 - Phase 5B.1 map editor sidebar

Replaced floating editor tools with a fixed sidebar, searchable asset families and variants, cached thumbnails, contextual tools and exact hover previews. Added placement ghosts, object move/rotation, and shortcut and save/load coverage. See [Map Editor](Map_Editor.md).

## 2026-12-19 - Phase 5B map editor

Added a tactical map editor with brush tools, elevation and depth, roads, bridges, ramps, modular terrain assets, undo/redo, versioned map saves and Army Builder playtesting. See [Map Editor](Map_Editor.md).

## 2026-12-19 - Phase 5A procedural battlefields

Added seeded biomes and geographic features, connected road and bridge networks, modular buildings, mission-aware map validation, Army Builder preview, and three playable showcases. See [Procedural Maps](Procedural_Maps.md).

## 2026-12-19 - Phase 4F AI difficulty and automated battles

Added four independent AI presets, seeded Army Builder AI playback and headless batches, pause/resume/termination, mission outcomes and bounded performance telemetry. Cached read-only LOS and reused assignment/odds buffers. Pursuit AI now plans an interception ahead of visible runners. See [AI automation](AI_Automation.md).

## 2026-12-19 - Phase 4E.2 objective-driven AI

Added mission-aware force assignments, activation priorities, objective movement and combat support, with either-side test controls and guidance logs. Existing manual commands and mission rules are unchanged.

## 2026-12-19 - Phase 4E.1 mission and objective framework

Added eleven original tactical tracks and seven variants, procedural deployment sites, mission setup and scoring, scanning, extraction, cargo, casualty records, and playable scenarios.

## 2026-12-19 - Phase 4D combined-arms AI

Added AI support for spotting and designation, indirect fire, artillery and homing, electronic warfare, infantry and battle armor transport, physical approaches, and special weapon effects. Added combined-arms and airlift scenarios and bounded decision benchmarks.

## 2026-12-19 - Army card layout

Moved pilot headshots above the shared-width health tracks, tightened stat spacing, and combined gold SUAs and blue SPAs in a wider three-line scroll area. Headshot crops adapt to visible hair and equipment.

## 2026-12-19 - Pilot portraits and quick force generation

Reframed portraits on dark graphite, enlarged the tactical portrait, and moved the army portrait between statistics and abilities. Force names are directly editable. Each force has separate preview and one-click generation controls. The dice button uses the current battle PV cap and the force’s last successfully previewed composition settings. Undo restores the replaced roster if it has not been edited since generation.

## 2026-12-19 - Procedural pilot identities

Expanded pilot names and callsigns, added editable faction-of-origin tags, and configured fictional naming and portrait weights. Added Clan mononyms, earned Bloodname checks and protections for indexed canonical identities.

## 2026-12-19 - Straight bridge approaches and unit placement

Kept bridge decks flat at their authored height and generated painted, straight ramps only for level changes. Unit bases and previews use the ramp crest for resting height without changing simulation elevation.

## 2026-12-18 - Terrain seams and bridge overlays

Bound bridge reachability to the actual deck, connected graded entrances using the original painted geometry, and closed exterior water columns while preserving flat water picking. Increased the visibility of supplied parallax details at tactical zoom.

## 2026-12-18 - Minimal parallax terrain

Replaced static grass scatter and previous terrain art with the local Razgriz minimal parallax surfaces, shared water and road maps, and dedicated elevation wall materials. Preserved terrain geometry and simulation rules.

## 2026-12-18 - Random forces, portrait framing and static terrain

Added per-force generation previews and explicit replacement confirmation, weighted pilot colors and tighter Army Builder portrait framing. Registered the optional local Razgriz grass and terrain surface packs and a 48×17 showcase with a standalone grass benchmark.

## 2026-12-18 - Modular portraits in the standalone Army Builder

Migrated recognized placeholder appearances on load, retired the old atlas and verified the existing pilot editor with the modular catalog. Added a player build check for the local catalog, shader, sprites and masks.

## 2026-12-18 - Modular pilot portraits

Integrated the local 108-variant portrait collection with mask-based URP recoloring, compatible randomized appearances, linked hair layers and non-destructive headgear. The pilot editor keeps the preview visible while scrolling through appearance controls. Army and tactical cards reuse cached composites. The existing army JSON and legacy portrait data remain supported.

## 2026-12-18 - Army Builder alignment, filtering and named saves

Aligned the statistics and abilities pane to the miniature while keeping the card height and three-line SUA viewport. Added an optional filter for units unavailable to both forces. Each force now saves through a name prompt, with explicit overwrite confirmation and revision checks for existing files.

## 2026-12-18 - Army Builder card and availability refinements

Army cards fit armor and structure within the statistics column and show SPA plus the three-line SUA pane beside it. New forces default to the Mercenary list. The shared browser retains unavailable variants with lock reasons, and drag eligibility is evaluated for each force. Fully locked variants stay in the browser and cannot start a unit drag.

## 2026-12-18 - Shared Army Builder configuration

Year, PV cap, historical restrictions, budget enforcement and optional battle rules now apply to both forces. The browser uses the shared battle year with destination-specific faction checks on drop. Each force retains its own faction, organization, command, BSP and pilot settings. Loading a force keeps the current battle setup. Verified both drop zones, transfers in both directions and reordering at 1920×1080.

## 2026-12-18 - Army Builder historical filtering

The embedded browser follows the active force’s year, faction and selection mode. The faction picker uses evidenced active periods. Free Worlds League has 439 deployable variants in 3061 in the local snapshot. Marik-Stewart Commonwealth is unavailable until 3082. Unrestricted selection retains implementation and class locks.

## 2026-12-18 - Three-column Army Builder

- Embedded the full Unit Browser alongside independently managed BLUFOR and REDFOR rosters, with per-force names, PV, BSP, file actions and expandable validation.
- Added drag-to-add, reordering, transfers, edge scrolling and removal with Undo. Transfers keep pilot identity and enforce receiving-force restrictions.
- Added compatible randomized starter pilots and a staged portrait, identity, Skill and SPA editor with independent and global shuffle controls.

Pipeline validation passed 434 Edit Mode and 108 Play Mode tests. The 1920×1080 layout, live miniature rotation, pointer transfers, drag cancellation and battle launch were verified. The Windows x64 build completed with zero warnings and errors.

## 2026-12-15 — Design baseline v0.1
Consolidated 15 design stages and latest decisions. Created human and Codex documentation, operating contract, specialist specifications and roadmap. No Unity project, implementation, build, rule verification or licensing review performed in this pass. Open decisions tracked in Game_Design and Rules_Reference. Future entries must distinguish design changes, code changes, test results and known issues.

## 2026-12-15 - Phase 1A battlefield foundation

Added the engine-independent hex core, three deterministic terrain fixtures, a shared-mesh URP battlefield, camera controls, terrain inspection and the Graphite & Amber prototype HUD. Added five Edit Mode cases and made Battlefield the startup scene. Added Git line-ending rules with binary formats preserved.
Pipeline validation passed five Edit Mode tests and the Play Mode map smoke check. Windows x64 build succeeded with zero warnings and errors.

## 2026-12-15 - Phase 1B miniature foundation

Added unit definition, occupancy, facing and selection logic; two team-based test pieces; a unit card and focus; private STL normalization; native LOD groups; and a repeatable miniature benchmark. Private sources and generated meshes are excluded from Git. Added three unit tests.

## 2026-12-15 - Phase 1C movement planner

Added deterministic ground BattleMech pathfinding, movement costs, occupancy and facing checks, waypoint planning with undo and cancel, a terrain-following preview, and confirmation-only movement. Documented verified AS:CE sources and the whole-cell adapter. Added Edit and Play Mode coverage.

### Phase 1C playtest corrections

Raised the test allowance to 12 inches with existing terrain rules intact. Added center pluses, 15% fill and brighter shared unlit ink. A board press on the last waypoint captures facing and release commits. UI, lost capture and cancellation cannot commit a move. Added reachability and input regressions.

## Phase 1D tactical UI

Added the data-bound Graphite & Amber tactical HUD, adjustable UI scale, unit card, icon and tag explanations, roster, objectives, event log and context controls. Added automatic last-segment movement facing, preserving press-and-hold override. Verified elevation, water, critical and heat references and added regression coverage.

### Phase 1D playtest corrections

Added remaining MV feedback and test deployments on both rough shelves. Verified default budget exhaustion and both directions through the scene's screen-space movement path. Kept AS:CE costs and the default deployment. Reduced the combat card to a compact name header, inline segmented readouts and a single critical row. Full information opens from the unit name. Empty ability groups stay hidden.

### Final Phase 1D corrections

Verified the default level-2 movement budgets on all three maps and added a playable Standard-map regression without changing movement costs. Added mouse-only name hover styling and a hand pointer. Registered Draconis Reach as the primary future campaign reference.

Verified the 18-inch Small-map route to level 2, restored the 12-inch prototype allowance and removed temporary diagnostics.

## Campaign specification and Phase 1 completion

Registered [Campaign Rules](Campaign_Rules.md) as authoritative and reconciled earlier references. Recorded Phase 1 completion at 7ae590f.

## Phase 2A initiative and turn sequence

Added seeded initiative, proportional alternating movement, authoritative activation and phase gates, manual opposition and combat/End extension points. Added regressions and clarified campaign salvage accounting, breach, progression precedence and debt rules.

## Phase 2B direct-fire preview

Added authoritative hex LOS, standard BattleMech arcs, range, terrain and movement modifiers, target legality and exact 2d6 probabilities. Added combat-phase target preview and LOS line to the existing HUD. Attack rolls, damage and subsequent milestones remain deferred.

### Phase 2B acceptance revisions

Reproduced the covered TN 7 lane and corrected defender choices along successive shared LOS borders. Matched terrain height to the unscaled Atlas, added clear, covered and blocked lanes and accessible level-3 rough, and added automatic initiative, targeting colors, target outline and declaration/skip controls.

## Phase 2B.1 movement modes and action bar

Added optional Sprint, direct Jump, Ground and Hold controls, committed-path playback, a compact action bar, pilot placeholders and the tactical action audit. Combat rolls and damage remain deferred.

Loaded 8-inch Jump MV from the shared prototype Atlas fixture for all four test units. Added a scene regression that selects Jump and lands each unit in activation order.

Revised the compact HUD, automatic acting-unit selection and shortcuts. Tab cycles ready units, Ctrl+Tab cycles combat targets, and Space confirms the locked movement plan or a legal declaration.

Added second-click confirmation for locked Charge, DFA and Melee targets. Adopted Lucide action icons and shipped the upstream license notices.

Added reachable enemy contact previews and binding Charge/DFA declarations during movement. Melee now requires legal contact and arc, and appears immediately before Skip. Updated physical icons. Dice and damage remain deferred.

Fixed OPFOR ghost paint and aligned the portrait to the three top card rows. Added Charge/DFA movement intent and the Standard/MEL selector, with fixed numbered shortcuts and V. Physical declaration validation and resolution remain later work.

Corrected compact MV to one hex value with a filled inline symbol and a lowercase j for jump-capable units. Prototype Atlases jump their full 12-inch allowance. JMPW/JMPS SUA ratings affect jumping target TMM.

## 2026-12-16 - Phase 2C attack resolution

Added seeded Standard, MAR and Dual-Factor combat rolls, single-roll physical attacks, exact hit previews, damage and critical-check results, and combat log entries. Standard is the default. Menu game settings select the method for the next fixture. The combat handoff resolves declarations while preserving simultaneous eligibility. Phase 2D owns damage application and critical effects.

Pipeline passed 81 Edit Mode and 21 Play Mode tests. Windows x64 build succeeded with zero warnings and errors.

## 2026-12-16 - Phase 2C.1 combat interface and flow

Added a five-entry input-transparent log overlay, exact floating attack odds, and explicit Charge/DFA approach-hex selection. Combat now skips units without legal actions and hands off automatically while resolving queued declarations. The complete Log remains available from Menu.

Phase 2C.1 refinement: Kept both attack previews, reduced the floating preview to odds and damage, and switched detailed panel controls to Lucide icons. Improved action contrast and added pre-confirmation Charge/DFA deselection and mode switching.

Phase 2C.1 HUD refinement: Compact 240 × 128 attack details, model-only target labels, selection-driven camera focus, amber attack mode and combat hotkeys 1–4. Removed the Combat context/Focus panel.

Phase 2C.1 responsive HUD: Replaced fixed attack detail sizing with measured Unity layout. The white X now cancels target selection without spending the action.

## 2026-12-16 - Phase 2D damage, critical hits, heat and destruction

Added immediate damage allocation with simultaneous return fire, deferred critical effects and board removal, BattleMech criticals, overheat previews and declarations, End-phase heat and shutdown, live effective stats, native destruction particles and elimination results.

## 2026-12-16 - Phase 2D.1 HUD refinements

Added fixture-only 4/4 durability and OV 2, darker team bases, contextual legal target cycling and inspection-only HUD state. Removed the movement prompt and consolidated Charge/DFA into existing attack previews. Verified BattleMech critical counters and updated tooltips.

Phase 2D.1 combat feedback: Added pooled per-point impacts and model-only miss wobble from resolved combat results. Respects the existing playback speed and leaves destruction playback intact.

Phase 2D.1 feedback refinement: Increased impact scale and lifetime, corrected residual miss wobble on pure hits, added heat emission and movement trails, and enabled switching between eligible Charge/DFA targets before confirmation.

## 2026-12-16 - Phase 2D.1 destination-first Charge and DFA

Choose a yellow legal approach, then click one eligible enemy in contact after movement playback. The attack is declared during Movement with no extra confirmation panel. The movement reservation preserves the ordinary budget and keeps the unit pending until the declaration.

Phase 2D.1 heat visibility: Added model-centered, shadow-free heat lighting. Confirmed from gameplay-camera renders in the Windows player that Heat 2 lights the nearby ground and cooling restores the cold render.

## 2026-12-17 - Phase 2D.1 effective stats and targeting camera

Restored a dedicated S/M/L row, highlighted modified effective ratings, centered the responsive attack panel and added smooth, non-cumulative target focus with zoom restoration.


## 2026-12-17 - Phase 2E.1 ground unit architecture

Added IndustrialMechs and tracked, wheeled and hover combat/support vehicles to the shared simulation. Ground profiles now drive terrain, LOS and physical eligibility, unit-specific criticals, motive and crew effects, heat participation and effective HUD stats. Added the separate mixed ground test scenario and movement, combat and HUD regression coverage.

## 2026-12-17 - Phase 2E.2 VTOL vehicles

Added altitude-aware VTOL routes, takeoff and landing, crash effects and vehicle motive integration. Mixed-unit testing now includes two VTOL profiles with ground-level team bases, flight playback, altitude controls and altitude-aware targeting. The VTOL SUA matrix records AMP, ARS, fire control, MEL restrictions and deferred weapon/transport abilities.

### Phase 2E.2 FLK completion

Added FLK damage for Standard and exclusive FLK roll designations for MAR and the approved Dual-Factor adaptation. Air-movement history, split-fire budgets, exact damage odds, expected damage and combat logs share the authoritative attack preview. The mixed fixture's tracked tank carries test FLK.

### Phase 2E.2 final controls

VTOL Hold now plans vertical travel in place. Selecting terrain level requests landing, with the existing movement costs and crash checks. Space or a second click confirms. Short right-click navigates back and right-drag rotates the camera.

## 2026-12-17 - Phase 2E.3 infantry

Added conventional infantry and battle armor with infantry terrain, facing, combat and damage rules. Added Anti-Mech, applicable Short HT effects, battle armor stealth and two mixed-scenario fixtures. Unit cards and actions adapt to infantry profiles.

## 2026-12-17 - Phase 2E.4 transport

Added IT/CAR and MT capacity, CT prebattle conversion, and one external MEC/XMEC mount. Movement now supports contact boarding, carrier-timed dismounts, half-MV follow-up and eligible VTOL drops. Combat redirects eligible hits to external riders, removes internal casualties and evacuates surviving riders. The mixed fixture has a bay carrier and Omni proxy. Contextual actions, highlights and manifests reuse the battlefield HUD.

## 2026-12-17 - Phase 2E.5 offensive and defensive SUAs

Added HT and exclusive point assignments, indirect fire and spotter timing, separate profiles and equipped ammunition, and armor, interception, critical and physical modifiers. Updated damage odds, the existing attack panel, readouts, combat log and mixed fixtures. Standard remains the default. The owner approved applying MAR HT designations with the existing shared pilot die in Dual-Factor.

### Phase 2E.5 VTOL Hold and transport validation

VTOL Hold now confirms an unchanged hover or landed hold in place and consistently previews legal vertical endpoints. Added a mixed-scenario IT7 carrier, CAR3 rifle team and CAR4 jump-capable battle armor. Tests exercise boarding, takeoff and flight, airborne drop, landing and ground unloading, as well as capacity, timing, and destruction of internal passengers.

### Phase 2E.5 elevated transport and log

Validated boarding, takeoff and unloading on a raised airlift fixture. A surface-level setup is landed, marked carrier hexes accept boarding clicks and Sprint cannot fund boarding. The recent and full combat logs now scroll vertically and keep their position while reading history. Movement readouts use a square glyph with the same numeric scale.

### Phase 2E.5 hollow movement glyph

Restored U+2B21 in the compact unit sheet and expanded information. The LegacyRuntime atlas reports a zero-advance entry at HUD text sizes, so the labels draw an inline hollow hexagon with a reserved glyph advance. Movement values and suffixes retain their existing formatting. Enlarged the outline by 40%, strengthened the stroke and added nonbreaking side spacing in both readouts.

## 2026-12-17 - Windows native rendering and HUD scale

- Start Windows borderless at the display's native resolution, with 1920×1080 as the configured desktop size. Use 4× MSAA at URP render scale 1.0 and remove the unused downsampled opaque texture.
- Rebase HUD scale so the former 80% appears as 100% with the same dimensions. Migrate saved proportions and retain uncompressed, full-size HUD icon imports.

## 2026-12-17 - Phase 2E.7 mixed-unit compliance

- Correct Watchdog to a six-hex light active probe while retaining full ECM. Preserve the +1 airborne modifier on delayed conventional Arrow IV and reject airborne homing targets for air-launched rounds.
- Apply independent armor modifiers to exposed transported battle armor hit by an artillery blast. Add the alternate mixed air-support fixture and a 1080p/80% manual checklist. Keep long unit names on one line and show the full name in the hover tooltip and unit details.

## 2026-12-17 - Battlefield HUD typography and confirmation layout

- Use fixed combat-log typography and match the expanded dock to the unit sheet height. Move attack confirmation to the top center with scrollable details.
- Improve inline icon weight, spacing and alignment. Remove the floating movement controls while retaining right-click undo and Escape cancellation.

## 2026-12-17 - Compact battlefield HUD controls

- Anchor the turn header and phase button in a fixed bottom-right row. The log starts collapsed in each battle and opens upward.
- Reduce HUD button sizes and render dice in larger, bold, high-contrast text with space for separate roll lines.

## 2026-12-17 - Battlefield HUD icon and flow refinements

- Replace the phase column with a single contextual phase button. Move Menu to the upper right and let the turn header collapse the recent log.
- Advance input-free phase steps while preserving legal combat, ECM and homing choices.
- Use hoverable vector icons for common unit stats, attack modifiers, support commands and compact combat records. Keep full chronological history in Menu.

## 2026-12-17 - Battlefield HUD layout

- Move turn status, recent log and phase controls into an aligned bottom-right dock. Keep terrain inspection upper-left and initiative results in the log.
- Add an expanding combat action row for applicable TAG, Narc, artillery, Arrow IV guidance and probe controls. Keep existing attack commands and hotkeys.

## 2026-12-17 - Phase 2E.6 terrain and artillery range follow-up

- Keep shared terrain columns upright at negative elevations by deriving their base from the lowest tile. Logical elevations and rules are unchanged.
- Expand the mixed scenario to 32×17 with named Long Tom, Arrow IV, forward TAG and range-target fixtures. Add scheduled long artillery impacts and arrival-turn Arrow IV homing.

## 2026-12-17 - Phase 2E.6 electronics and artillery

Added ECM/ECCM modes and shared cyan coverage outlines, probe inspection, configured C3 networks, additional TAG and Narc attacks, semi-guided profiles and on-board artillery with area damage and seeded scatter. The mixed fixture exercises the new controls. The owner selected the nearer hex for odd-inch cannon scatter.

### Native HUD typography

Replaced the legacy runtime bitmap font with Roboto Regular 400 and a shared TextMeshPro SDF atlas. Retained native overlay rendering and the 100% HUD scale. Inline icons and the movement hex use explicit TMP sprites with aligned baselines.

### Horizontal attack preview

Grouped the range header, seven modifiers, roll and outcome, and attack controls into compact horizontal rows. The centered firing mode name and arrows cycle legal options in either direction and refresh the prediction. Overheat and roll designation controls appear when applicable.

### Phase 2F.1 alternate ammunition

Added a default-off battle rule, fitted AC/LRM/SRM firing modes, and Cluster, Copperhead and Flechette artillery choices. MAR ammunition designations and the approved shared-die Dual-Factor adaptation preserve rolled values for unrelated effects. Added a dedicated test scenario and documented dependency-gated payloads.

### Phase 2F.2 pilot abilities

Enabled SPAs and alternate ammunition by default, with independent next-battle toggles. Added validated SPA loadouts, passive movement and combat modifiers, Human TRO and Swordsman choices, and a dedicated pilot fixture. Documented remaining timing windows and Phase 3 ownership.

### Phase 2F.3 battlefield support and detailed history

- Added scenario-funded one-use air, artillery and mine support with fixed TNs, scatter, opposing Air Cover reactions and terrain-aligned previews.
- Added a combined BSP/SPA test scenario with four published budgets, defaulting to 12 points per side. BSP defaults on. Existing scenarios keep their authored budgets.
- Added the persistent Detailed combat log menu switch. Expanded entries show actual modifiers, dice, damage, heat, critical and ability interactions. Compact history remains selectable.

### Phase 2F.4 environmental conditions

- Added optional environmental effects with normal conditions on the default maps. Added Storm and Corrosion and Low Gravity and Fire scenarios, an independent fire fixture switch, and terrain-aligned environment and searchlight overlays.
- Connected verified weather, light, gravity, temperature, wind, smoke, EMI, solid ice and corrosive-pool effects to movement, previews, damage and detailed history. Building CF and advanced terrain mutation are deferred.

### Detailed combat history refinement

- Detailed history records modifier sources, actual attack and effect dice, per-point MAR/Dual-Factor outcomes, intermediate damage, defense and heat calculations, and applied armor, structure and critical changes. Fixed-TN support, artillery, ammunition and environmental rolls include their own calculation sources.
- The dock and full history use 12.75-point Roboto Regular TMP/SDF text. Compact entries, scrolling and the persistent menu switch remain available.

### Phase 2F.5 buildings and structural damage

- Added replacement-table construction profiles, shared footprints and CF, interiors, rooftop and floor movement, building LOS and wall protection.
- Added urban attacks, collateral damage, capacity collapse, rubble, artillery/BSP and fire interactions. Detailed history records structural calculations.
- Added Urban Combat and Urban Fire test scenarios with building and CF inspection.

## 2026-12-18 - Phase 2F.5 bridges and water depth

Added shared-CF elevated spans, ground and rooftop access, below-deck clearance, deck targeting and collapse with fall damage. Added a level water surface independent of bed elevation, the 0–11″ depth palette and physical depth readouts. Added River crossing and Urban overpass scenarios with a deep channel span and a building skybridge. Detailed history records structural damage, overload, fall distance and destruction.

## 2026-12-18 - Phase 2F.5 street and bridge art

Added a private STL import workflow for 13 reusable street patterns, a shared stylized paint texture, terrain-backed street tops, cropped bridge meshes, and a street catalog scenario. River and urban spans use the same connector geometry and retain their bridge rules. Licensed redistribution remains unverified, so the adapted meshes are local and the tracked project includes native fallbacks.

## 2026-12-18 - Dedicated street and bridge showcases

Added three selectable street, water bridge and urban bridge showcases with the private imported kit, playable opposing units and independent menu rows. Fixed overlapping rows for the earlier street and bridge fixtures.

### Phase 2F.5 building controls and bridge approaches

Building interiors share the contextual Load and Unload actions. Ordinary movement now previews legal rooftop destinations without Roof or Floor buttons. All test maps and scenarios live in the Scenarios submenu. The river, overpass and showcase approaches use straight road geometry with matching ramp halves on elevation changes. Shared bridge CF, clearance and water rules continue to use the authoritative map.

### Phase 2F.5 bridge clearance and elevation selection

Movement routes keep each reachable surface distinct and verify headroom along the committed path. Contextual chevrons select among legal heights for the destination. The urban showcase has a stacked crossing over the existing overpass.

### Phase 2F.5 elevation action and fixed HUD dock height

Moved elevation cycling to the movement action bar and bound it to the physical key left of 1. The unit sheet uses a fixed height with three visible ability rows. The expanded combat log shares the sheet height and stays aligned with the turn header.

### Phase 2F.6 optional ground rules and elevation preselection

Added default-on individual switches for Hull Down, Hitting the Deck, Digging In, Expanded Ground Ranges, Planted Fields, Extreme Depth and existing BSP minefields. Added the optional-rules fixture, posture and range calculations in the detailed log, and coverage for remaining dependencies. The apostrophe action now appears on selection when multiple elevations are reachable and supports preselection before a waypoint.

## 2026-12-18 - Phase 2G gameplay UI

Added the contextual MAR Multi-target editor, shared authoritative previews and allocation validation, target markers, linked rear/forward controls and dedicated MAR and mixed HUD review scenarios. Updated the action audit and regression checks for target admission, point editing, confirmation, log output and menu coverage.

## 2026-12-18 - Phase 2H tactical rules audit

Added tracked/wheeled AMP surface movement from the replacement tables. Verified same-turn on-board Arrow IV homing through 42 inches with arrival-turn TAG. Corrected off-board scatter distance, unit-artillery blast elevation and passengers, and launch-turn heat handling. Added boundary regressions, an amphibious test unit in Mixed HUD review and a final tactical acceptance checklist.

Applied the approved building adaptation. One infantry or BA unit can occupy the highest interior floor per footprint. Entry and exit use Load/Unload. Adjacent interior LOS requires matching absolute elevations. The HUD reports occupancy and keeps normal rooftop destinations available.

## 2026-12-18 - Phase 2H.1 movement and End choices

Added whole-route paved movement bonuses, deliberate End Phase overheating, active STL and depth-aware UMU swimming with separate shore transitions. Added a combined test scenario, HUD controls and rule readouts, deterministic regressions and a persistent reports directory convention.

## 2026-12-18 - Phase 2H.2 tactical reactions

Added staged point defense, RAMS, attack rerolls, critical effect rerolls and combat reaction HUD. Extended MAR split allocation and Standard Multi-Tasker, corrected Inferno conversion and magnetic-pulse grouping, and added Tracer and artillery illumination. Added reaction and ammunition fixture coverage. See the [implementation matrix](Action_Audit.md#phase-2h2-reactions-ammunition-and-split-fire) for remaining limitations.

### Phase 2H.2 Swarm and Swarm-I

Added Standard retargeting and the owner-approved independent point searches in MAR and Dual-Factor. Successful original points remain on target. Dual-Factor follow-ups retain the accepted pilot die. Added alternate-target previews, detailed dice tracing, two ammunition fixtures and regression coverage.

## 2026-12-18 - Phase 2H.3 tactical compliance

Added advanced vegetation and terrain hazards, route interruption and terrain evolution, tactical withdrawal, morale and recovery, authored command abilities and Tactical Genius. The Terrain, retreat and command fixture exercises the new contextual actions. See the [compliance matrix](Action_Audit.md#phase-2h3-tactical-compliance) and [acceptance checklist](Testing.md#phase-2h3-manual-acceptance).

## 2026-12-18 - Phase 3A unit database import

Added the private offline MekBay schema v1 import through 3061, including source reconciliation, independent historical availability, shared chassis model references and a catalog-to-simulation adapter. Entries with unsupported profile requirements remain indexed with deployment reasons. Existing fixtures retain their authored profiles. The local export and normalized data stay outside Git and player builds.

### Phase 3A full-catalog revision

Schema v2 retains all 10,213 MekBay records with complete source statistics and era data. The 3061 cutoff and enabled classes are configurable battle policy, evaluated alongside simulation support. The default unlocks 2,556 imported units, with 7,657 retained as locked entries. The separate generic rifle profile and existing scenarios remain available.

## 2026-12-18 - Phase 3B historical availability

Added schema v3 validation of the complete MekBay snapshot, queryable MUL era/faction evidence, independent unrestricted selection and strict simulation guards for unverified abilities. The audit preserves date conflicts, incomplete faction histories and gaps between era listings without inferring extinction. Two optional standalone scenarios exercise actual local catalog cards. Existing fixtures remain available.

## 2026-12-18 - Phase 3C unit browser

Added an in-game browser for the private MekBay catalog. Chassis groups, recycled rows, sortable search results and combined catalog/historical filters support all imported variants. Locked entries are hidden by default and explain their restrictions when inspected. Complete printed cards and native era evidence share the existing Graphite & Amber and Roboto UI, with local model or 3D placeholder previews. No army construction changes.

## 2026-12-18 - Phase 3D army builder

Added transient Allied and Enemy rosters using the existing browser. Historical and sandbox checks, official Skill-adjusted Combat PV, separate pilot/command/BSP budgets, optional roster organization and pre-initiative support reservation all feed the existing battle setup. Added roster editing, deployment and rule-boundary tests. Pilot identity editing and roster persistence remain deferred.

Phase 3D follow-up: Sandbox can retain a per-side PV target and display its overage while permitting deployment. Historical play and sandbox with an enforced cap still block an over-budget launch. Catalog compatibility checks also apply when the target is advisory.

## 2026-12-18 - Phase 3E pilot customization

Added session-only pilot identities, callsigns, original modular placeholder portraits, random identity and appearance, and validated Skill, SPA and command editing in the Army Builder. Tactical cards and expanded details show the assigned pilot and portrait. Battle snapshots preserve pilot customization across restart. Printed unit profiles, campaign progression and persistent army files are outside this change.

## 2026-12-18 - Phase 3F army persistence

Added named army saves, load, rename, duplicate, recoverable delete and JSON exchange. Stable roster entry and pilot IDs survive round trips. Current catalog repricing, eligibility and battle settings are reapplied to loaded forces, retaining blocked rows with their configuration. Army Builder equips supported weapon and artillery ammunition before deployment. The existing sandbox planning-target setting round-trips with other army restrictions.

## 2026-12-18 - Terrain notification startup fix

Renamed the custom hex terrain subscriber to avoid Unity's reserved Terrain callback. Terrain, building and bridge view subscriptions now follow the active battlefield and detach during replacement or teardown.

## 2026-12-18 - Army Builder card grid

Replaced the roster list with responsive cards, isolated interactive miniature previews, independent expansion and three scrollable SUA rows. The compact header and settings expose the existing PV, BSP, force and unit operations without changing their rules.

## 2026-12-18 - Razgriz terrain integration

Registered the private base-less FBX catalog, generated three-level prefabs, and added a playable showcase for paved connections, multi-hex and stacked buildings, glazing, linked ruins and a recessed excavation. Existing grid, rules and bridge scenarios remain in place.

## 2026-12-19 - Phase 4A utility movement AI

Added deterministic enemy movement, configurable role and personality scoring, decision logging and four movement scenarios. Combat declarations remain manual.

## 2026-12-19 - Phase 4B utility combat AI

Added automatic enemy unit targeting, weapon mode and melee selection, and passes in constructed battles. Damage forecasts discount queued attacks across all three resolution methods. Added independent manual combat control, decision logs and two combat test scenarios.

## 2026-12-19 - Phase 3G force organization and generation

Added shared Track scale limits, per-force BSP and half-unit capacity, editable groups, and bounded cohesion scoring for configurable force generation. The Army Builder retains independent force saves, preview confirmation and quick-generation Undo.

## 2026-12-19 - Pilot editor and portrait framing

Reorganized the existing pilot editor into a live summary and five tabs with compatible part pickers and ten independent color channels. All pilot portraits use the existing Army Builder crop.

## 2026-12-19 - Phase 4C AI heat and risk

Added legal overheat evaluation and next-turn heat risk to enemy combat, cooling and escape evaluation to movement, configurable personality scaling, heat decision diagnostics and two playable fixtures.

## 2026-12-19 - Phase passing and Windows focus

The phase icon passes the acting side's remaining optional actions in quota order. Unit skipping and mandatory effects still use the existing rules. Windows builds release a promoted topmost window and cancel held input gestures when focus changes.

## 2026-12-21 - Campaign battle integration and headquarters

Added advanced campaign Edge reactions for movement, indirect weapon spotting, split-fire Patient and eligible weapon setup. Added salvage valuation and acquisitions, ransom, emergency infantry detachments, regular military assignments and career transitions. The strategic map now provides company readiness, quick access to campaign services and direct Advance Month and travel previews. Campaign tests cover seeded 12-, 36- and 120-month runs for both careers.
