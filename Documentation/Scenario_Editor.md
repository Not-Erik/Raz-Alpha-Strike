# Scenario Editor

Open **Menu → Scenario Editor**. The editor initially copies the current battlefield. Use its hamburger to start a new draft, load, save, duplicate, import, export, switch to the Terrain Editor, validate or playtest. **Choose map** offers the opening battlefield, the local map library, blank maps and a seeded generator by size and biome. Replacing a marked map asks before clearing positions and sites. Force and objective definitions are retained so their references can be reviewed. Undo or redo a map replacement to restore its terrain edit history and authored placements. The generator reserves locations for the selected template and available forces. Validate edited objectives after generation.

The fixed sidebar shares the Map Editor's searchable family and variant lists, context rows, selection readout, validation icon and camera. Select **Forces**, **Markers** or **System**. Use **Force (H)** to open the existing Army Builder and **Apply forces** to return both rosters. Configure faction and pilot details there. Open Database Editor from the mission settings to manage records and cosmetic assignments, then return to the same draft. That session has separate draft state from the main Army Builder.

| Control | Scenario use |
| --- | --- |
| B / Place | Select a roster entry or marker and click the battlefield. Start a zone from a BLUFOR or REDFOR variant, then add hexes to its selected entry. |
| E / Erase | Clear unit positions and markers in the brush. With an existing zone selected, erase only its cells. |
| F / Details | Edit the selected unit, site, objective or system setting. |
| I / Sample | Select a unit or site at a hex. |
| R / Rotate | Rotate a placed unit in 60-degree increments. |
| V / Move | Select a placed unit or site, then click its destination. |
| Ctrl+Z / Ctrl+Y | Undo and redo scenario edits. Terrain editing retains its own undo history. |
| Ctrl+S | Save the current scenario. |

Escape or a short right-click cancels a move or closes a dialog. Right drag rotates the view. Use the hamburger to switch between scenario and terrain modes without closing the draft. Both undo histories stay available. A saved scenario includes the current logical terrain even if the terrain copy has no separate saved map.

## Setup, objectives and playtesting

- In **System → Battle**, select **Mission and battle settings** and open Details. Set the template, attacking side, year, scale, home edges, seeds, turn limit, optional rules and each side's manual or AI control and difficulty.
- Turn 0 places a unit before initiative. With an automatic turn or position, the selected template supplies it. Reinforcement zones accept a turn window. Authored arrival cells retry on subsequent turns if occupied. Starting damage and heat change the unit readout without changing its database profile. Commander assignment uses the existing command rules.
- Put extraction cells on the boundary. The original exit move still requires 2 inches of unspent allowance. The author can specify exact cells and eligible turns. The authored cells replace the template exit pattern for that side.
- Map structures can serve as named sites. On eligible empty terrain, a building marker creates a logical objective structure with configurable height and CF. Cargo count, public or hidden visibility, and site names are editable in the marker tools. Use **Automatic placement** to materialize editable template sites or return to the template placement.
- **System → Objectives** supports template objectives, an editable template copy or custom objectives. Each side can have multiple conditions. Select unit type or individual roster entries for unit-based goals. Set measure, threshold, VP, site, deadline, dependency and visibility in Details. Custom scoring uses the same mission engine. The scenario may select the template result, objective-based victory, points, or elimination.
- Validate before launching. Structural rules reject conflicting deploy hexes, missing references, locked profiles, incompatible unit types, impossible time windows and invalid exits. Unopposed route estimates warn about short budgets or inaccessible goals. They cannot predict enemy interference. Playtest initializes a fresh battle. Use **Menu → Return to Scenario Editor** to resume the draft.

## Local files and known issues

Version 1 JSON lives under the game's persistent data directory in **Scenarios**. Each file has scenario and map GUIDs, a logical map snapshot, stable catalog variant, model and asset IDs where assigned, force, pilot and slot IDs, and scenario overrides. Sites have IDs that remain stable when moved, and placed catalog sites retain their source IDs. Legacy saved maps acquire stable identifiers on read and persist them when saved. Older scenario snapshots remain playable. Portable files reference locally installed models and portraits. Import and export use absolute .json paths. Saving and export write atomically, overwrites require confirmation, and unsupported versions and malformed data fail validation. Campaign assets and media are outside this format. Existing scenario menu fixtures remain available.

Phase 5C's miniature painting collection test requires its separate private fixture assets. The Retreat AI baseline remains defender-favored. In the 5C prepared batch, attackers won 1 of 18 and drew 1, and completed the two-thirds scan target in 0 of 18. Phase 5D retains existing template scoring and deadlines.
