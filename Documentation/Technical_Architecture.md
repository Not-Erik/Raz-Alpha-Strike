# Technical Architecture

## 03 | Battlefield and camera

Exactly three rectangular tactical sizes: Small 16×17 = 272 hexes; Standard 32×17 = 544; Large 48×17 = 816. These are chosen mapsheet-style dimensions, not a claim about official AS play-area dimensions. No alternative layouts or seams. Proposed flat-top hexes and axial coordinates; verify orientation and coordinate convention. Discrete integer elevation, no hardcoded maximum; generator/editor limits may apply. Use official movement costs, facing (six directions), stacking, LOS and terrain interactions.
Support every applicable official terrain type, with common terrain first: clear, rough, rubble, light/heavy woods and jungle, hills, cliffs, depressions, water depths, roads, pavement, bridges, destructible buildings, mud, swamp, sand, snow, ice, magma and exotic types later. Compatible terrain properties can coexist in a hex. Terrain definitions are moddable.
Bake hex borders into top-face textures, not a permanent grid overlay. Elevation numbers on hover/selection only. Show terrain information, reachable hexes, route/cost preview, selected firing arcs, toggleable ranges, target LOS, deployment zones and persistent objectives. Unit names and health bars optional; team bases always visible. Automatic pathfinding plus manual waypoints, final facing selection, preview and cancellation before commit.
Orthographic camera: 360-degree rotation, tilt, pan within bounds, zoom, focus selected unit, optional AI/combat tracking, instant or adjustable transitions; never below terrain. Fog options: disabled (all visible) or unit visibility (terrain always visible, enemies require detection). No full terrain fog. AI obeys the same visibility rules.

## 04 | Unit data and army builder

Separate chassis (identity, tonnage, description, shared miniature), variant (official stats, SUA, base PV, introduction and availability), and individual instance (pilot, skill, damage, experience, history). Eventually cover all applicable official variants. Filter by unit type, chassis/variant, year/era, faction, PV, size, movement, role, SUA and tech base.
MekBay is the chosen primary data source (https://mekbay.com); verify access, provenance, licensing, historical granularity and redistribution before extraction. Local offline database; preserve source and version. Strict faction/year eligibility in Skirmish and Campaign, with official or explicitly custom acquisition exceptions; unrestricted Sandbox. Mods can add chassis, variants, overrides, factions, miniatures and availability lists; no custom eras. Custom unit editor enters AS stats/SUA/PV manually, not a full construction system.
Army builder uses Combat PV, no formation bonuses or required formations. Manual, random and saved/preset forces; Battlefield Support allowance tracked separately. Pilots may be procedural or handcrafted. Modular 2D illustrated sci-fi portraits inspired by the MiniMech reference, not copied assets. Pilot editor: name, callsign, gender, faction, portrait/import, skill, SPA, personality, optional biography; save/edit/duplicate/import/export and recruitment eligibility.

## 05 | Tactical AI

Custom Utility AI rather than reproducing Aces card decks. Commander AI chooses objective-driven priorities and coordination, without a commander personality. Unit AI uses role, capabilities, position, terrain, threats and objectives; pilot personality modifies risk and tactical choices (e.g., shy defensive versus arrogant aggressive). Six personality attributes were discussed; exact names and ranges require recovery or owner confirmation. Do not invent them as approved values.
Easy, Normal, Hard and Expert alter decision quality, not unit statistics or dice. AI uses identical rules, information and visibility as player. Support AI-versus-AI spectator mode, optional decision/debug logs and moddable weights/personality definitions. Automated headless simulations must be possible.

## 13 | Modding

Data and asset mods officially supported on both platforms; code-level changes via open-source project, dedicated runtime code mods deferred (Windows initially if later adopted). ZIP with manifest.json, thumbnail.png, Data/, Models/, Textures/, Maps/, Audio/, Localization/. Manifest name, author, version, description, dependencies, compatible game versions; stable ID and schema version recommended. Mod Manager import/export, enable/disable, load order, dependency/conflict detection, compatibility warnings, profiles, save active mod list, offline installation. Moddable units, pilots, factions, terrain, maps, biomes/features, scenarios, contracts/events, economy, AI weights, paint, UI themes/icons, audio, exposed rules, localization. No custom eras. Editors enable creation without Unity or code. Validate packages and reject unsafe paths/executable payloads; define deterministic overrides and migration policy before release.

## 14 | Technical architecture

Unity 6 LTS (exact version to verify), C#, URP, Input System, UI Toolkit subject to mobile validation, JSON, SQLite local unit database, GLB models, PNG textures, OGG music, WAV/OGG SFX, ZIP mods, Git. Offline Windows/Android. Verify runtime GLB/SQLite/OGG support and Android IL2CPP compatibility; do not assume native runtime import. Prefer native engine functionality, minimal dependencies, no paid assets or proprietary services. Use Shader Graph/lightweight shaders, Unity LOD, Particle System, Audio Mixer and Test Framework where appropriate. Custom hex pathfinding, combat, Utility AI and campaign logic.
Separate pure C# simulation from Unity presentation. Tactical, Campaign, AI and Map engines depend on core data/rules/RNG, not rendering. Presentation consumes state/events and submits validated commands. Headless simulations and seeded replay; avoid frame-time dependence. Versioned saves with backups, mid-battle state, campaign history, mod list and RNG state; import/export Windows/Android. Data schemas and save compatibility from first phase. Target 60 FPS, minimum 30 on representative devices, maximum 816 tactical hexes; actual device requirements pending. Private repo initially, local reference books outside public distribution. Suggested D:\UnityDev\AlphaStrike and D:\UnityDev\References; verify actual paths.
## Phase 1A implementation

AlphaStrike.Battlefield.Core has no Unity references. It owns axial geometry, rectangular bounds and fixed map fixtures. AlphaStrike.Battlefield.Presentation maps tile IDs to labels and color in Assets/Battlefield/TerrainCatalog.json and owns rendering, camera, input and inspection. Each map uses odd-q offset bounds, with odd columns shifted half a hex toward +Z. Offset coordinates are zero-based. The six named directions are relative to +Z north. Elevation stays integer in core and uses a 0.36-unit visual step.

Columns share a mesh and four terrain materials. A baked texture supplies the top-face borders. Selection swaps the tile material. The Graphite & Amber prototype uses the existing Unity UI package with Input System UI events. The design's UI Toolkit choice remains subject to mobile validation. Pointer selection and UI buttons accept touch through the input path. Dedicated touch camera gestures and device validation remain open.

## Phase 1B units

UnitDefinition provides stable identity and display data. UnitState stores team, hex and facing. UnitRoster owns occupancy and selection, rejecting duplicate hexes and foreign selection. Unity presentation resolves the definition ID to a private mesh set and owns colliders, team base, shared materials and LODGroup. Test pieces use prototype definition data without rulebook stats. Team colors are independent of the shared body material. Unit placement is a fixture, with no movement or terrain legality rules.

## Phase 1C movement

MovementPlan searches the bounded axial map for cheapest costs from the current waypoint using a stable row-major tie break. It caches distances and parent links until a waypoint changes, then computes paths on hover changes. The plan owns provisional state. UnitRoster commits occupancy, facing and the activation only on confirmation, and a roster revision invalidates stale plans. Presentation reuses meshes for translucent reachable cells and route ribbons, uses a 50% transparent LOD piece for the destination, and keeps the two-button action bar in screen space. The reachable mesh carries 15% fill, solid borders and a center plus per hex. Both ink materials share one unlit shader with a small brightness multiplier. Only release from the pointer that started a valid board hold can commit the move.

## Phase 1D readout and tactical HUD

The fixture definition loads from PrototypeAtlas.json. UnitProfile stores card capacity and base statistics, UnitReadout is an immutable display snapshot, and UnitState retains position, facing and activation. The HUD reads these without resolving combat. Native Unity UI panels route pointer input through the existing blocker and Input System. Health tracks tessellate as single graphics, with capacity-driven rows. The event drawer receives actual movement confirmations. The route model supplies last-edge facing to previews and held destinations, preserving zero-step facing.

## Phase 2A turn authority

BattleTurn owns the seeded initiative stream, phase, side quotas and eligibility snapshot. The roster checks that authority when opening and committing movement, and its revision invalidates stale plans. The combat side hook supplies ordered declaration batches, while separate End hooks apply effects and step heat. The HUD only reads turn state and submits commands. Both sides use manual fixture controls.

## Phase 2B direct-fire geometry

CombatGeometry evaluates authoritative hex terrain, building heights, unit positions and committed movement. BattleTurn owns the turn and side gate. The battlefield colliders only select a target for the UI. The preview and its line do not declare attacks or change state.

### Phase 2B presentation and declarations

The visual terrain step is 0.775 units, about half the normalized Atlas body height. Unit/ghost placement, sidewalls and movement geometry share the step. The LOS line matches that scale without contributing to adjudication. Combat previews support unit and building declarations; declaring or skipping spends the acting unit's combat opportunity. Declaration batches still hand off by side and perform no attack or damage resolution.

## Phase 2B.1 movement and actions

The plan owns mode, route and facing. Jump checks a straight hex trajectory and stores one landing. A future Charge or DFA intent can be validated separately without weakening normal occupancy. Playback samples the committed route, moves the unit root and base together, and gates new board commands until visual synchronization. The action bar binds each implemented ID to an icon, phase, key, eligibility and command. Further SUA actions fit the same interface.


### Ground-unit profiles and runtime effects

`UnitProfile` defines type, ground motive system, abilities and printed stats. `UnitState` owns ordered permanent movement, motive and weapon effects, turn-limited crew stun and effective values. The shared planner checks terrain, height and occupancy through the profile. Combat geometry uses logical occupancy level and height, and the End step uses the target's critical table. Unity binds the same state to the unit card, available actions, base, ghost, animation and destruction effects. Mixed fixture JSON contains temporary data; type IDs for later units are reserved without enabling their participation.

### VTOL altitude and flight

A unit keeps its occupied hex and optional absolute altitude separately. The movement planner uses a layered shortest-path search for VTOL edges, while keeping existing waypoint, facing, commitment and activation interfaces. Combat geometry reads committed level and movement use. Vehicle critical resolution invokes the same crash damage for motive loss and illegal landing at their respective rule boundaries. Flight playback animates the model above the ground-level base and uses independent visual picking colliders for each.

### Ground transport

A parsed capacity profile owns IT/CAR, CT conversion and MT bay doors. A passenger remains in the roster while leaving the map occupancy index. The turn owns the carrier's unload window and any half-MV continuation, so deployment consumes no additional initiative slot. Damage uses authoritative passenger links at allocation and cleanup. Unity consumes passenger lifecycle events to hide/reposition pieces and refreshes the existing action bar, contact overlay and roster.

## Phase 3A local catalog

The offline MekBay import and simulation adapter are defined in [Unit_Database.md](Unit_Database.md). The versioned local JSON snapshot retains the complete export outside Unity assets. Battle eligibility applies a configurable introduction-year and class policy alongside implementation support. The catalog exposes historical year/era/faction evidence, including unknown and conflicting states, separately from runtime compatibility and cutoff policy. Existing fixtures retain their authored profiles.

## Phase 3E pilot assignments

Army slots own immutable `BattlePilot` assignments keyed by pilot GUID. The assignment carries identity, Skill, SPA and stable portrait layer, variant and palette IDs. With each valid edit the draft replaces the pilot and projects its combat training into a separate battle definition. Deployment captures both in the same snapshot, with force-level command offices and selections tracked separately. `UnitRoster.TryPlace` checks that pilot Skill and training agree with the projected profile before accepting the assignment. The presentation resolves portrait IDs through the data-driven manifest and shares sprite resources across views. The simulation carries no Unity sprites, colors or random identity generator.

## Phase 3F army persistence

`ArmyFile` is the versioned data contract shared by the Army Builder and the local library. `ArmyLibrary` owns JSON, path handling and disk revisions. `ArmyDraft.FromFile` projects current catalog statistics and validation separately. A retained record can have a display label, pilot and loadout even when it has no playable definition. The battle path still accepts only validated snapshots. Saves contain roster configuration and refer to catalog variants by stable ID. Runtime state and catalog statistics stay in their existing systems.

## Phase 4A movement utility

The [movement policy](Movement_AI.md) lives in Core. It queries legal plans, scores read-only projections and returns a normal movement plan and facing. The battlefield controller schedules enemy activations and reuses the human movement playback and history path after authoritative confirmation.
