# Roadmap

## 15 | Roadmap and release gates

Phase 1 is complete at `7ae590f` (29 Edit Mode and 9 Play Mode tests passed, with zero Windows build warnings or errors). The campaign phases follow [Campaign Rules](Campaign_Rules.md).

Phase 0: verify Unity/Git/Codex integrations, permanent guide, references/errata, architecture, project and tests. Gate: reproducible environment and baseline build. Phase 1: all three maps, terrain/elevation, camera, placeholders, team bases, selection/movement/facing/pathfinding, HUD. Gate: controllable battlefield. Phase 2: official tactical rules, all damage modes, SUA/options/BSP, log/probabilities. Gate: complete manual battle and source-backed tests. Phase 3: licensed/authorized MekBay pipeline, database, eligibility, PV, army builder, pilots. Gate: valid historical forces. Phase 4: commander/unit AI, personality, objectives, difficulties, AI simulations. Gate: complete AI match with no cheating. Phase 5: generation/editor/scenarios/skirmish/sandbox/saves. Gate: standalone playable alpha.

- **Phase 6 — Visual/audio polish.** Finish the miniature, paint, terrain, effects, portrait and audio work. Gate: a cohesive visual and audio alpha.
- **Phase 7 — Campaign.** Build the strategic map, careers, contracts, EPV, markets, repairs, refits, salvage, reputation and loans. Gate: a persistent campaign loop.
- **Phase 8 — Dynamic universe.** Build dynamic warfare, conditional events, strategic consequences, progression and recovery. Gate: a dynamic campaign beta.
- **Phase 9 — Modding, licensing and Windows release.** Complete the Mod Manager, editor and release documentation, optimization, bug fixes and licensing review. Gate: a Windows release candidate subject to owner approval.
- **Phase 10 — Android support and optimization.** Validate Android builds, touch, mobile UI, memory and performance, and cross-platform saves. Gate: a playable Windows and Android release.

Build moddable schemas, mobile-aware architecture, tests and save versioning from Phase 1. Each phase must be reviewed by owner before scope expansion. Outstanding: rights/data access, errata/source validation, exact rules interactions, economy reconciliation, personality names, detection, strategic map layout, event handling, asset quality and Android performance.
### Phase 2B.1

Movement modes, presentation playback and the compact action bar extend accepted Phase 2B. The [action audit](Action_Audit.md) records later tactical dependencies and preserves pilot interaction for Phase 3 and broad UI changes for Phase 2G. Phase 2B.1 validates and queues Charge, DFA and Standard/MEL declarations. Phase 2C resolves queued declarations with simultaneous effects before extending damage modes and dependent actions per the audit.

### Phase 2C

Attack resolution is implemented and awaits owner acceptance. Phase 2D consumes structured attack results in their recorded order and applies damage and critical effects at the appropriate phase boundary. See [Rules Reference](Rules_Reference.md#phase-2c-attack-resolution).


### Phase 2E.1

Ground unit architecture adds IndustrialMechs and ordinary single-hex tracked, wheeled and hover combat/support vehicles. The mixed fixture and Atlas regression map are separately selectable. VTOL flight, infantry, battle armor, transport and unit database ingestion remain later milestones.

### Phase 2E.2

VTOL combat/support profiles share the vehicle rules and add altitude, flight routes, landings, LOS and crashes. Mixed ground scenario includes a landed scout and an airborne amphibious support proxy. Infantry, battle armor, transport, advanced VTOL attacks and weapon SUA allocation remain future milestones.

### Phase 2E.3

Conventional Infantry and Battle Armor are playable on standard ground terrain. The mixed fixture adds a foot platoon and a jump-capable stealth squad. Anti-Mech and infantry combat rules share the existing phases, attack previews and damage system. Submersible movement, building interiors, transport and unit import remain separate work.

### Phase 2E.4

The mixed fixture adds a conventional infantry/Mech bay carrier and an Omni proxy for internal or external battle armor transport. Ground transport includes load timing, dismount moves, airborne troop deployment and destruction consequences. Packaged cargo, aerospace bays and unrelated abilities remain separate work.

### Phase 2E.5

Offensive and defensive SUAs use the common declaration, attack result and End Phase paths. The mixed fixture provides legal standard, indirect, special-weapon and optional ammunition shots against passive defenses. Point defense that requires player allocation, ECM/ECCM, electronic spotting, sensors and artillery stay gated. The [action audit](Action_Audit.md#phase-2e5-offensive-and-defensive-sua-matrix) tracks remaining interactions.

### Phase 2E.6

The mixed fixture supports ECM/ECCM, active probe inspections, C3 range sharing, TAG, Narc and on-board artillery. See the [SUA matrix](Action_Audit.md#phase-2e6-electronics-and-artillery-matrix) for advanced scenario and reaction dependencies.

### Phase 2E.7

Mixed-unit rules and regression gate. The ground and alternate air-support fixtures support owner review at 1080p/80% HUD scale. The [compliance review](Action_Audit.md#phase-2e7-compliance-review) records verified rule paths, known limits, and unresolved source conflicts.

Phase 2F.1 adds the default-off alternate ammunition rule, firing and artillery choices, and a dedicated fixture. See the [ammunition matrix](Action_Audit.md#phase-2f1-ammunition-matrix) for supported profiles and dependencies. Later 2F optional rules remain gated.

Phase 2F.2 adds special pilot abilities and enables both SPA and alternate ammunition by default. See the [SPA matrix](Action_Audit.md#phase-2f2-spa-matrix) for pilot limits, supported effects, and timing dependencies. Pilot customization remains in Phase 3.

Phase 2F.3 adds scenario-funded Battlefield Support. See the [implementation matrix](Action_Audit.md#phase-2f3-bsp-matrix). Campaign purchases remain under [Campaign Rules](Campaign_Rules.md).

Phase 2F.4 implements the [environmental fixture matrix](Action_Audit.md#phase-2f4-environmental-matrix). Building and CF work remains in 2F.5.

Phase 2F.5 adds the [urban combat fixtures and structural rules](Action_Audit.md#phase-2f5-buildings-and-urban-terrain). General map editing remains in Phase 5.

Phase 2F.6 adds the verified optional-rule paths in the [coverage matrix](Action_Audit.md#phase-2f6-optional-rule-coverage). The matrix records rules still blocked on scenario data, timing, or hex adaptations. MAR split-fire UI remains Phase 2G and the final compliance review remains Phase 2H.

Phase 2G adds MAR split-fire and linked REAR/forward selection to the tactical HUD. The [UI action audit](Action_Audit.md#phase-2g-gameplay-ui) maps implemented commands to the MAR and mixed HUD review fixtures. The final rules compliance review remains Phase 2H.

Phase 2H rechecks the supported tactical rules and the action matrix, implements tracked/wheeled AMP and corrects unit-artillery timing, scatter, blast and heat integration. The [compliance matrix](Action_Audit.md#phase-2h-compliance-matrix) and [manual acceptance checklist](Testing.md#phase-2h-manual-acceptance) record coverage and open rules. Phase 3 remains gated on owner review.

Phase 2H.1 implements the paved-route bonus, deliberate overheating, active STL and UMU swimming and records their rules and test fixtures in [Action Audit](Action_Audit.md#phase-2h1-tactical-follow-up). Phase 3 remains behind the tactical acceptance gate.

Phase 2H.2 adds the [reaction, ammunition and split-fire follow-up](Action_Audit.md#phase-2h2-reactions-ammunition-and-split-fire). The matrix tracks remaining reaction windows and payloads. Phase 3 remains gated on owner review.

Phase 2H.3 adds terrain hazards, tactical withdrawal and morale, and independently applicable command abilities. See [the tactical compliance matrix](Action_Audit.md#phase-2h3-tactical-compliance) for the implemented and deferred rules. Phase 3 remains gated on owner review.

## Phase 3A unit import

The [complete local catalog and offline importer](Unit_Database.md) keep all source variants. Configurable battle unlocks use the current simulation support and introduction year. Historical eligibility validation, force-building integration and browser UI follow this milestone.

## Phase 3B database and historical validation

The [catalog query and validation workflow](Unit_Database.md) uses native MUL era listings with independent implementation and cutoff policy. It includes database-driven historical and unrestricted battle fixtures. Exact extinction and reintroduction dates are unavailable in the source. The browser is available in Phase 3C.

## Phase 3C unit browser

The [Unit Browser](Unit_Database.md#phase-3c-browser) provides chassis groups, complete card inspection, historical evidence and model previews using the local catalog. The selection event returns stable UUIDs. Army construction is available in Phase 3D.

## Phase 3D army builder

The [Army Builder](Army_Builder.md) creates two validated forces and starts a battle with their selected skills, command assignments and separately budgeted support. Training progression remains a later milestone.


## Phase 3E pilot customization

[Pilot customization](Pilot_Customization.md) adds transient identity, Skill, SPA, officer assignments, force command selections and modular portraits to drafted forces. Campaign advancement remains deferred.


## Phase 3F army persistence

[Army Persistence](Army_Persistence.md) stores reusable named forces apart from the catalog and live battles. Version 1 carries unit, pilot, setup and loadout choices. Current validation and revised PV are applied on load. Campaign storage and Phase 4 AI are separate milestones.

## Phase 4A movement AI

[Utility movement AI](Movement_AI.md) handles enemy movement in constructed battles and four test scenarios.

## Phase 4B combat AI

[Utility combat AI](Combat_AI.md) selects enemy unit targets, weapon modes, legal melee attacks and passes.

## Phase 3G force organization and generation

Sequence this milestone after 4B and before 4C. The [force organization and generation specification](Force_Organization.md) covers scale presets, organizational groups and cohesive random forces. Persisted group membership and roles support future 4E coordination. Campaign application stays in Phase 7.

## Phases 4C–4F

- 4C covers heat and overheat strategy.
- 4D covers special attack strategies.
- 4E covers coordinated tactics.
- 4F may include optional AI-vs-AI benchmarking.

Android-specific work is deferred to Phase 10.

## Phase 5D scenario editor

The [Scenario Editor](Scenario_Editor.md) authors and playtests stock and custom missions with reusable terrain and forces. It preserves the existing Retreat balance baseline.

## Phases 5E and 5F

[Skirmish and Sandbox](Skirmish_and_Sandbox.md) reuse Army Builder, the mission briefing and Scenario Editor. They provide independent persistent drafts, reproducible Quick Battle, sandbox limits and rematches.

## Phase 5G

[Battle saves](Battle_Saves.md) preserve ongoing tactical simulations and support named slots, autosave and Continue.

## Phase 5H

[Tactical settings](Tactical_Settings.md) organize the main menu and retain display, visual, audio, camera and gameplay preferences.

## Phase 5I

The tactical alpha audit exercises both battle setup routes, editors, checkpoints and mission outcomes. The known Retreat imbalance remains tracked for tuning under the existing objective rules.

## Phase 6A

[Tactical sound effects](Audio_Assets.md#tactical-effects) connect the local Razgriz catalog to gameplay and interface presentation.

## Phase 6B

[The native mixer and soundtrack](Audio_Assets.md#mixer-and-soundtrack) use independent levels and catalog playlists.

## Phase 6C

Pooled combat and movement effects follow the same confirmed shot, damage, artillery and structural events as sound. The original static miniatures, heat light and ECM perimeter remain in use.

## Phase 6D

Terrain and structure rendering retain the existing local asset packs, visible hexes and physical depths. On deeper live edits the terrain foundation extends downward independently of the water surface.

## Phase 6E

The [miniature coverage audit](Miniature_Painter.md#tactical-alpha-visual-coverage) records exact and substitute model coverage. Existing pilot framing, recoloring, birth-faction rules and legacy migration remain shared among tactical and editor portraits.

## Phase 6F

The UI review retains existing screen layouts and typography. Persistent settings use clear value readouts and disable only unavailable adjustments.

## Phase 6G

The [tactical alpha validation gate](Tactical_Alpha.md) covers the Windows player, seeded battle results, save replay, assets and audio. Phase 7 campaign work is separate.

## Phase 7A strategic atlas

[Strategic Map](Strategic_Map.md) covers the offline planetary database (7A.1), hexmap (7A.2), history and navigation (7A.3), and map filters and database overrides (7A.4). The development atlas browses later source years independently of the 3061 campaign start lock. The campaign economy, contract generation, travel execution and dynamic events remain separate.

## Phase 7B–7L campaign

[Campaign Rules](Campaign_Rules.md) specifies the approved campaign decisions and the following sequence.

| Phase | Gate |
| --- | --- |
| 7B | Versioned state, deterministic monthly calendar, transaction previews, integer C-Bill postings, travel, and save/load |
| 7C | [Campaign creation](Campaign_Creation.md), including career, commander, starting roster and persisted atlas entry |
| 7D | [Campaign economy](Campaign_Economy.md), including monthly markets, military requisitions and financing |
| 7E | [Campaign personnel](Campaign_Personnel.md), including progression, Edge, injuries and quoted hires |
| 7F | [Campaign Workshop](Campaign_Workshop.md), including monthly repair availability, recovery, ammunition, refits and settlement APIs |
| 7G | [Campaign Contracts](Campaign_Contracts.md), including regional offers, negotiations, monthly tracks, support and reputation |
| 7H | [Campaign Battles](Campaign_Battles.md), including manual deployment, headless resolution, resume and settlement |
| 7H.1 | Predeployment terrain relocation, hire obligations, three-roll employer procurement and manual or automatic campaign Edge reactions |
| 7H.2 | Advanced movement, spotting, split-fire and before-dice Edge reactions. See remaining gaps in [Campaign Battles](Campaign_Battles.md#edge). |
| 7I | [Campaign Salvage](Campaign_Salvage.md), ransom, barracks and emergency deployment |
| 7J | [Military Career](Campaign_Military.md), assignments, rank, enlistment and discharge |
| 7K | Strategic map headquarters, company and system panels, and advance and travel previews |
| 7L | Windows campaign validation and seeded 12-, 36- and 120-month runs. See the local Phase 7 completion report for open gates. |

[Campaign Calendar](Campaign_Calendar.md) defines the implemented Phase 7B boundary.

## Phase 8A–8H dynamic universe

Phase 7L is accepted. Follow the authoritative [Strategic Simulation design and execution checklist](Strategic_Simulation.md). The sequence is historical data and calibration (8A), military economy (8B), logistics (8C), disputes and wars (8D), historical diplomacy and civil wars (8E), player campaigns (8F), strategic interface (8G), and validation and balancing (8H). Android remains Phase 10.

The Phase 8 validation report tracks remaining historical coverage and balance limitations. Later historical
start locks and external dataset requirements remain in effect.

## Phase 8.1 historical audit and strategic corrections

The [Phase 8.1 audit](Strategic_Simulation.md#phase-81--historical-audit) expands the historical timeline,
corrects the FedCom Civil War front model and tunes defensive replacement for Border Disputes. Local reports
record preset coverage, seeded comparisons, and remaining source limitations.

## Pre-Phase 9 tutorial gate

[Tutorials](Tutorials.md) covers the supported game through the current campaign and strategic phases. The library
combines seeded tactical and Army Builder exercises, every registered mission template, contextual help and
reference lessons for workflows tied to player saves or assets. Completion lives in its own player data file.
