# Strategic map

## Local MekHQ conversion

Unity **Tools → AlphaStrike → Convert local MekHQ strategic data** reads a MekHQ 0.51.0 installation as an immutable source. The converter opens ZIP entries and faction files for reading. It uses the installed Unity C# runtime and existing Newtonsoft package. It never starts MekHQ or Java. For an unattended conversion close the live Editor and use the installed Editor with:

```powershell
& $unity -batchmode -quit -projectPath D:\UnityDev\AlphaStrike -executeMethod AlphaStrike.Battlefield.StrategicMekHqImport.ConvertFromCommandLine -mekhq-source D:\Games\MekHQ-0.51.0\MekHQ-0.51.00 -logFile D:\UnityDev\Reports\StrategicImport.log
```

Optional arguments are `-strategic-data <external-folder>` and `-mekbay-catalog <local-v3-JSON>`. Live Pipeline can call the same public `Convert(source, destination, mekBay)` method in the open Editor. The interactive menu uses `ALPHASTRIKE_MEK_BAY` for the optional crosswalk. The default dataset directory is `%LOCALAPPDATA%\AlphaStrike\StrategicData`. Set `ALPHASTRIKE_STRATEGIC_DATA` before launching Unity or the game to use a different external directory.

## Schema v1

`strategic-mekhq-v1.json.gz` is gzip-compressed UTF-8 JSON. It has attribution, revision, source hashes, systems and faction definitions. System IDs are namespaced source IDs. Numeric SUCS keys are supplementary and optional. Coordinates are doubles in light-years. Q/R are Terra-centered, flat-top display cells at 2 LY pitch. Connector IDs, including co-located pairs, are retained separately from named occupancy. Each record carries its archive/member or faction-file locator.

System facts are compact dated changes, sorted by date and original order within a date. Date 0 denotes undated input. Body −1 denotes system-level data. Other body indices identify source orbital bodies, with a separate primary-body index for planetary information. Date precision follows source data. Faction name/capital changes supplied only by year have year precision and become visible on January 1 in the browser. Dated changes overlay each body and field independently. Same-day rows remain available and the last explicit field wins on that body. More than one active claim is displayed as contested even when claims are on distinct bodies. Unclaimed, unknown, abandoned and undiscovered remain distinct. A last dated claim persists until another recorded change. Sparse records and inherited values do not establish verified continuous sovereignty.

Facts carry Source, Inferred, Procedural or Override provenance. Source may itself contain generated MekHQ data. Missing citations and values remain missing. Technology and industry can show independent inferred ratings from the corresponding socio-industrial grades (A through E map to 5 through 1; F also maps to 1). An explicit caller opt-in can obtain deterministic noncanonical defaults for missing ratings. Exact founding is not inferred from first claim. Narrative production claims, facility prose, generated markets, biome rules and calculated MekHQ travel are outside automated extraction. Infrastructure facts such as HPG and recharge station flags are evidence, with no campaign service or access guarantee. Do not derive wealth, military production, contracts or services from sparse source flags.

Faction records preserve source and historical identifiers, dates, colors, names, capitals, and structured active years and leadership records. Optional reconciliation uses exact historical code, falling back to unambiguous name; native MUL IDs remain distinct from MekHQ political identities. Source owner codes without a faction record remain visible as codes.

## Data handling

MegaMek Data © 2025 The MegaMek Team, CC BY-NC-SA 4.0 according to the local legal text and file notices. The underlying BattleTech rights and redistribution scope remain unresolved. Keep all original and derived datasets external to Git and distributable builds, including exported overrides that contain local source data. This project contains converter code and original synthetic tests. [License text](https://creativecommons.org/licenses/by-nc-sa/4.0/legalcode.en) · [Upstream data-format notes](https://megamek.org/development/2025/02/17/Planetary-System-File-Rework.html)

## Historical atlas

Open **Strategic Map** from the main menu. Drag the map to pan and scroll to zoom. Search current or historical names, or select a visible system. Ambiguous names stay separate. Enter a date in YYYY-MM-DD format. The atlas opens centered on Terra. Frame fits the full named atlas.

Named systems are centered on Terra-relative 2 LY flat-top hexes. The imported systems need no relocations. Custom coordinates use the same nearest-hex geometry and can explicitly resolve collisions to the nearest unoccupied center while keeping astronomical coordinates. Connector markers are optional and use original coordinates.

Territory uses the nearest recorded owner within a 10 LY display radius around a known, singly owned named system. It never overwrites a named hex or grows from a connector or an unknown/disputed claim. Hex edges form borders. Ties use stable source IDs. The region paint is a display approximation. Capital markers use dated names and require a matching current claim.

## History, routes and estimates

The 32 supplied years are browsable through Presets. Exact event dates are identified where verified; the other choices are year-end snapshots. BULLDOG began in 3059, so 3058 is labeled Pre-BULLDOG. The 3067 choice shows the transition before the 3068 Jihad era, and 3081 shows the post-Jihad transition. HPG blackout is a date label; the map does not infer missing infrastructure outages from it. Ownership evidence covers 2086-10-31 to 3152-12-31 with sparse early records. The date browser is independent of the campaign starting lock. [Official era ranges](https://masterunitlist.battletech.com/eras) · [Era Report: 2750 preview](https://battletech.com/wp-content/uploads/10%20Previews/E-CAT35222%20BattleTech%20Era%20Report%202750_Preview.pdf#page=10) · [Catalyst timeline with BULLDOG](https://battletech.com/wp-content/uploads/2011/11/BattleTech%2016%20Month%20Calendar%20Lo.pdf#page=13) · [War of 3039](https://www.sarna.net/wiki/War_of_3039) · [Tukayyid](https://www.sarna.net/wiki/The_Battle_of_Tukayyid) · [HPG blackout](https://www.sarna.net/wiki/Blackout)

Select an origin, press **Route from selected**, then select a destination. Paths minimize jumps first and astronomical distance second. Sorted IDs resolve ties. The graph uses exact original positions, a 30 LY limit, spatial buckets and all connectors. Coincident nodes remain separate without zero-length jumps. Undiscovered named nodes are filtered at the chosen date; abandoned or unknown geography remains navigable and ownership does not restrict jumps. Frame route fits all intermediate nodes. Physical distances and estimates appear in the scrollable details panel. Nothing executes travel.

Draconis Reach printed p. 26 (PDF p. 28) gives tracked transportation at (50 SP + 50 SP × jumps) × Contract Scale and floor(jumps / 4) separate months. Hinterlands printed p. 18 (PDF p. 20) uses ceil(jumps / 4), with no formula correction found in local v2.41. The Draconis Reach master errata thread had no correction to the tracked-jump formula. [Draconis Reach errata](https://www.battletech.com/forums/index.php/topic,90893.msg2134065.html#msg2134065) A zero-jump route has zero charge, with the 300 SP × Scale lump sum shown for other routes as a reference. Employer coverage and a provisional seven days per jump are estimates. Optional external strategic-settings-v1.json fields: Version (1), LatestCampaignStart (30611231) and DaysPerJump (7). The settings file belongs beside the external catalog.

## Map modes and overrides

Political, Wealth, Technology, Industry, Population and Environment modes share the same coordinates and dated data. Use Filters for faction, biome, atmospheric/physical condition, ratings and specific products. Territory remains an explanatory ownership layer. Production markers show structured entries only. The player marker requires a supplied location, and contracts are absent until a later phase. System information identifies the provenance of ratings and visible fields. Optional biome hints are coarse estimates from the available atmosphere, temperature and water facts. The tactical generator can consume StrategicPlanetaryProfile in a later phase. Current Skirmish and Sandbox rules are unchanged.

Open **Editors → Database Editor → Systems or Factions**. General edits names, coordinates, color and capital. Abilities edits default planetary properties. Availability edits dated properties and multi-faction ownership. Read recent source entries above the dated form. Save persists only overrides; Validate reports proposed placement without saving. Restore removes the local override, including removable custom systems. Ctrl+Z/Ctrl+Y use the database editor history. Import merges override records by stable ID and validates the entire atlas. Export to a new external JSON path. A case with occupied hexes requires explicit nearest-free placement. Exact duplicate named coordinates and edits to Terra’s origin are rejected.

The external strategic-overrides-v1.json stores only versioned edits and custom stable system IDs. Existing archive IDs, factual provenance and original coordinates remain intact in the baseline. The Windows player opens the effective snapshot when entering the atlas. Import and export are local workflows. Presets contain dates and labels, with no MekHQ records embedded in the player.
