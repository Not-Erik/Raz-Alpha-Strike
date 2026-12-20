# Phase 3F army persistence

In **Menu > Army Builder**, click **Save** on the BLUFOR or REDFOR header. The naming dialog starts with that force’s current name. Saving under a new name creates a separate entry. If the name matches an existing save, ignoring case, **Overwrite** replaces that entry. **Cancel** returns to the naming dialog and leaves the file intact. Empty and invalid filename-style names are rejected. If older saves share a name, load the intended copy first or choose a unique name. Each force’s **Load** opens its library picker.

- **New draft** starts an empty named army on the force whose library is open after confirmation. **Save draft** saves the roster as it stands, even if it still has deployment blockers. Renaming through the library changes the saved name and leaves in-memory roster edits intact.
- Select a saved army to **Load**, **Rename**, **Duplicate**, **Export JSON** or **Delete**. Load replaces that force’s draft after confirmation. Duplicate gives the copy a new army ID and new unit and pilot IDs. Delete moves the original JSON to the library's `Trash` directory. Restore it outside the game by importing that JSON.
- Import and export use an absolute path to a `.json` file. Export copies the selected saved revision and requires a new filename in an existing folder. Import validates the shape, copies the army into the library and assigns a new army ID if a library filename would collide. Imported unit and pilot IDs remain stable. Use Duplicate to field an independent copy against its original.
- Use **Force options > Selected unit options** after selecting a unit to fit compatible weapon and artillery ammunition. The separate values are the existing fitted payloads, and the established restriction of one non-standard type per attack still applies (AS:CE pp. 143–146, v7.02 replacement Alternate Munitions Table). The current battle setting governs alternate ammunition availability.

## Schema v1

Files are indented UTF-8 JSON under `Application.persistentDataPath/Armies`, named by the army GUID. On Windows, the parent is the AlphaStrike company/product folder under `%USERPROFILE%\AppData\LocalLow`. The schema is independent from the private MekBay catalog version.

| Object | Fields |
| --- | --- |
| Army | `version`, `armyId`, `name`, `restrictions`, `organization`, `commandAbilities`, `bspBudget`, `support`, `units` |
| Restrictions | `historical`, `year`, `factionId`, `pvBudget` (null for unlimited sandbox), `allowSandboxPvOverage` |
| Support order | Named `type` and `quantity` |
| Unit | Roster entry GUID `id`, stable catalog `variantId`, fallback `label`, `officer`, `weaponAmmo`, `artilleryAmmo`, `pilot` |
| Pilot | Pilot GUID `id`, `name`, `callsign`, `skill`, SPA codes in `spa` and `portrait` layer/variant/color IDs |

Load recalculates Combat PV and validates variants, pilot training, loadout, setup restrictions and current battle toggles. Missing or locked records retain their saved IDs and customization. The roster shows a deployment blocker and reports the total as incomplete if any profile cannot be priced. Replacement keeps the unit and pilot IDs and requires compatible training and ammunition. Clear incompatible equipment or edit training deliberately before replacing a unit. Unavailable portrait art uses a preview fallback. Saving unchanged portrait choices preserves their IDs.

JSON stores roster configuration. The local catalog, canonical card statistics, combat damage, turn state, artwork and campaign progression live outside this format. Loading restores the force’s faction and roster data under the current shared battle setup. Files retain their saved year, mode and PV settings until explicitly saved again, when the builder writes the current shared settings into the existing schema. Repeating an army across sides requires an independent duplicate.

Writes take a local library lock, flush a temporary file in the destination directory and atomically move or replace it. A changed revision blocks stale save, rename or delete operations. The limit is 4 MiB per file. Invalid JSON, unknown structural fields and unsupported versions are reported and left on disk. There is no prior army version to migrate. The game can retain an unknown SPA code within a valid v1 roster so it can be reviewed or removed deliberately.

Pilot records can include optional `OriginFaction` and `CultureId` tags. `OriginFaction` stores **Faction Born**, independently of a force’s faction and roster transfers. New values reference existing faction IDs. Existing v1 files without these tags load with unknown birthplace and keep their saved name and appearance. An explicit legacy Canopus label resolves to `mul:33`. The two cat-ear variants require that birthplace, and headgear does not erase a valid saved selection.

Phase 3G extends v1 with optional scale, Custom limits, map override, group metadata and per-unit group IDs. Legacy files without explicit groups reconstruct their old order-based groups on load. Save, import and export preserve explicit memberships and roles. Duplicating a saved force remaps group IDs along with the unit and pilot IDs. Loading a force into the editor keeps the current shared battle settings.

Phase 5C.1 adds optional `modelAsset`, `paintAsset` and `paintScheme` references to each saved unit. Older version 1 saves load without conversion. Paint files remain local. Missing visual references survive loading and use the normal fallback.
