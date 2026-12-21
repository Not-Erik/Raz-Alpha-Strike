# Strategic map

## Local MekHQ conversion

Unity **Tools → AlphaStrike → Convert local MekHQ strategic data** reads a MekHQ 0.51.0 installation as an immutable source. The converter opens ZIP entries and faction files for reading. It uses the installed Unity C# runtime and existing Newtonsoft package. It never starts MekHQ or Java. For an unattended conversion close the live Editor and use the installed Editor with:

```powershell
& $unity -batchmode -quit -projectPath D:\UnityDev\AlphaStrike -executeMethod AlphaStrike.Battlefield.StrategicMekHqImport.ConvertFromCommandLine -mekhq-source D:\Games\MekHQ-0.51.0\MekHQ-0.51.00 -logFile D:\UnityDev\Reports\StrategicImport.log
```

Optional arguments are `-strategic-data <external-folder>` and `-mekbay-catalog <local-v3-JSON>`. Live Pipeline can call the same public `Convert(source, destination, mekBay)` method in the open Editor. The interactive menu uses `ALPHASTRIKE_MEK_BAY` for the optional crosswalk. The default dataset directory is `%LOCALAPPDATA%\AlphaStrike\StrategicData`. Set `ALPHASTRIKE_STRATEGIC_DATA` before launching Unity or the game to use a different external directory.

## Schema v1

`strategic-mekhq-v1.json.gz` is gzip-compressed UTF-8 JSON. It has attribution, revision, source hashes, systems and faction definitions. System IDs are namespaced source IDs. Numeric SUCS keys are supplementary and optional. Coordinates are doubles in light-years. Serialized Q/R are display hints. The player reconstructs the approved 10 LY layout from X/Y so previously converted v1 data continues to load. Connector IDs, including co-located pairs, are retained separately from named occupancy. Each record carries its archive/member or faction-file locator.

System facts are compact dated changes, sorted by date and original order within a date. Date 0 denotes undated input. Body −1 denotes system-level data. Other body indices identify source orbital bodies, with a separate primary-body index for planetary information. Date precision follows source data. Faction name/capital changes supplied only by year have year precision and become visible on January 1 in the browser. Dated changes overlay each body and field independently. Same-day rows remain available and the last explicit field wins on that body. More than one active claim is displayed as contested even when claims are on distinct bodies. Unclaimed, unknown, abandoned and undiscovered remain distinct. A last dated claim persists until another recorded change. Sparse records and inherited values do not establish verified continuous sovereignty.

Facts carry Source, Inferred, Procedural or Override provenance. Source may itself contain generated MekHQ data. Missing citations and values remain missing. Technology and industry can show independent inferred ratings from the corresponding socio-industrial grades (A through E map to 5 through 1; F also maps to 1). An explicit caller opt-in can obtain deterministic noncanonical defaults for missing ratings. Exact founding is not inferred from first claim. Narrative production claims, facility prose, generated markets, biome rules and calculated MekHQ travel are outside automated extraction. Infrastructure facts such as HPG and recharge station flags are evidence, with no campaign service or access guarantee. Do not derive wealth, military production, contracts or services from sparse source flags.

Faction records preserve source and historical identifiers, dates, colors, names, capitals, and structured active years and leadership records. Optional reconciliation uses exact historical code, falling back to unambiguous name; native MUL IDs remain distinct from MekHQ political identities. Source owner codes without a faction record remain visible as codes.

## Data handling

MegaMek Data © 2025 The MegaMek Team, CC BY-NC-SA 4.0 according to the local legal text and file notices. The underlying BattleTech rights and redistribution scope remain unresolved. Keep all original and derived datasets external to Git and distributable builds, including exported overrides that contain local source data. This project contains converter code and original synthetic tests. [License text](https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode.en) · [Upstream data-format notes](https://megamek.org/development/2025/02/17/Planetary-System-File-Rework.html)

## Historical atlas

Open **Strategic Map** from the main menu. Drag the map to pan and scroll to zoom. Search current or historical names, or select a visible system. Ambiguous names stay separate. Enter a date in YYYY-MM-DD format. The atlas opens centered on Terra. Frame fits the full named atlas.

Named systems occupy Terra-centered, flat-top hexes at 10 LY between adjacent centers. The validated atlas retains all 3,186 named systems in distinct cells. At this pitch 100 use deterministic relocation, with a maximum of two hexes. Natural cells are reserved first and excess worlds take the nearest free center, in stable ID order. Connector markers remain optional at their exact astronomical coordinates. Neither cell assignment nor political influence changes routing coordinates.

Political colors join settled regions with uniform faction fill. An empty cell needs two known owned systems within 48 LY, including a nearest owner within 32 LY, measured on the display grid. Stable IDs break ties. A single-cell gap can close within 38 LY if all six neighbors already share that faction. Named unknown, independent, abandoned and contested systems keep their states. Connectors provide no territorial influence. Single shared edges mark neighboring territories. Empty cells remain visual geography. Capital markers require dated ownership evidence.

## History, routes and estimates

The 32 supplied years are browsable through Presets. Exact event dates are identified where verified; the other choices are year-end snapshots. BULLDOG began in 3059, so 3058 is labeled Pre-BULLDOG. The 3067 choice shows the transition before the 3068 Jihad era, and 3081 shows the post-Jihad transition. HPG blackout is a date label; the map does not infer missing infrastructure outages from it. Ownership evidence covers 2086-10-31 to 3152-12-31 with sparse early records. The date browser is independent of the campaign starting lock. [Official era ranges](https://masterunitlist.battletech.com/eras) · [Era Report: 2750 preview](https://battletech.com/wp-content/uploads/10%20Previews/E-CAT35222%20BattleTech%20Era%20Report%202750_Preview.pdf#page=10) · [Catalyst timeline with BULLDOG](https://battletech.com/wp-content/uploads/2011/11/BattleTech%2016%20Month%20Calendar%20Lo.pdf#page=13) · [War of 3039](https://www.sarna.net/wiki/War_of_3039) · [Tukayyid](https://www.sarna.net/wiki/The_Battle_of_Tukayyid) · [HPG blackout](https://www.sarna.net/wiki/Blackout)

Select an origin, press **Route from selected**, then select a destination. Paths minimize jumps first and astronomical distance second. Sorted IDs resolve ties. The graph uses exact original positions, a 30 LY limit, spatial buckets and all connectors. Coincident nodes remain separate without zero-length jumps. Undiscovered named nodes are filtered at the chosen date; abandoned or unknown geography remains navigable and ownership does not restrict jumps. Frame route fits all intermediate nodes. Physical distances and estimates appear in the scrollable details panel. Nothing executes travel.

Draconis Reach printed p. 26 (PDF p. 28) gives tracked transportation at (50 SP + 50 SP × jumps) × Contract Scale and floor(jumps / 4) separate months. Hinterlands printed p. 18 (PDF p. 20) uses ceil(jumps / 4), with no formula correction found in local v2.41. The Draconis Reach master errata thread had no correction to the tracked-jump formula. [Draconis Reach errata](https://www.battletech.com/forums/index.php/topic,90893.msg2134065.html#msg2134065) A zero-jump route has zero charge, with the 300 SP × Scale lump sum shown for other routes as a reference. Employer coverage and a provisional seven days per jump are estimates. Optional external strategic-settings-v1.json fields: Version (1), LatestCampaignStart (30611231) and DaysPerJump (7). The settings file belongs beside the external catalog.

The atlas remains a historical browser. The separate [campaign calendar](Campaign_Calendar.md) uses a confirmed transaction for travel, billed in integer C-Bills using the Draconis Reach tracked estimate.

## Map modes and overrides

Political, Wealth, Technology, Industry, Population and Environment modes share the same coordinates and dated data. Use Filters for faction, biome, atmospheric/physical condition, ratings and specific products. Political tiles remain dated context when system filters hide unrelated markers. Contested and abandoned visibility controls apply to those named tiles as well. Other map modes color system cells. Production markers show structured entries only. The player marker requires a supplied location, and contracts are absent until a later phase. System information identifies the provenance of ratings and visible fields. Optional biome hints are coarse estimates from the available atmosphere, temperature and water facts. The tactical generator can consume StrategicPlanetaryProfile in a later phase. Current Skirmish and Sandbox rules are unchanged.

Open **Editors → Database Editor → Systems or Factions**. General edits names, coordinates, color and capital. Abilities edits default planetary properties. Availability edits dated properties and multi-faction ownership. Read recent source entries above the dated form. Save persists only overrides; Validate reports proposed placement without saving. Restore removes the local override, including removable custom systems. Ctrl+Z/Ctrl+Y use the database editor history. Import merges override records by stable ID and validates the entire atlas. Export to a new external JSON path. New coordinate edits into an occupied natural hex require explicit nearest-free placement. Previously saved v1 overrides automatically project onto the 10 LY layout without rewriting the override file. Exact duplicate named coordinates and edits to Terra’s origin are rejected.

The external strategic-overrides-v1.json stores only versioned edits and custom stable system IDs. Existing archive IDs, factual provenance and original coordinates remain intact in the baseline. The Windows player opens the effective snapshot when entering the atlas. Import and export are local workflows. Presets contain dates and labels, with no MekHQ records embedded in the player.

## Phase 7A.5 rendering and profiling

The strategic view uses a viewport-resolution render target and a dedicated orthographic URP camera. Tactical world rendering and covered tactical panels are suspended while the atlas is open. Chunked meshes retain terrain, shared borders and markers. Camera motion does not regenerate those meshes. The optional hex grid is procedural. World TMP labels are pooled, culled and refreshed on a movement threshold. Graph, ownership snapshots and a bounded set of displayed terrain meshes are retained during browsing. Native atlas rendering stops between camera or layer changes.

For the comparable development-player benchmark, enable Frame Timing Stats before a Pipeline development build. Run the player with --benchmark-strategic-map followed by an absolute report filename prefix. The harness uses 1920×1080, VSync off, an uncapped frame rate and reproducible galaxy, regional and local camera paths. It writes per-view screenshots and CPU, GPU, draw, mesh, allocation, date and query measurements. Restore Frame Timing Stats before the normal release build if it was previously disabled. See the Phase 7A.5 report for methodology and baseline.

Add `--benchmark-strategic-campaign` to inspect the Phase 8 layers. The player opens an unsaved seeded Fourth
Succession War fixture with the external atlas. It captures an active invasion and detailed news in addition
to the galaxy, regional and local views. Check the reported resolution and inspect the captures before drawing
visual conclusions.
