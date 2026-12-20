# Database Editor

Open **Menu → Database Editor**. The interface has four tabs.

- **Units** shows Variants and Chassis in one browser. General, Combat, Abilities and Availability expose the appropriate fields. Source identity, historical evidence and implementation limits remain protected. Assign a chassis model for its variants or override one variant. Paint/Recolor stores a cosmetic default for the selected variant.
- **Unit Models** lists installed models by name. Orbit the live preview by dragging and zoom with the wheel. Open Model Editor for developer regions and alignment.
- **Pilots** edits named presets using identity, training and portrait selectors. Presets remain available in Army Builder.
- **Objects** edits the placement palette name and enabled state, or creates a preset that references an installed object. Placement still uses the registered geometry and rules.

Use **Validate**, **Save**, **Disable** or **Restore** to manage overrides. Duplicating an imported unit retains its source profile and supported abilities. Custom variants require a compatible chassis and explicit introduction year. Historical availability requires source evidence.

The file is `Application.persistentDataPath/Database/Overrides.json`. Use `-database-overrides <path>` for a separate test file. Version 1 remains readable and accepts optional variant paint references. Existing faction, terrain, battlefield support and objective asset overrides remain in the file and continue to work. Import validates and merges entries by their stable references. Export writes a new JSON file containing properties and references. Keep MekBay-derived exports and private artwork local.

Model precedence is individual roster unit, database variant, chassis, then automatic resolution. Missing artwork uses an existing fallback or proxy and retains the saved reference. External content still requires local registration.

Ctrl+Z and Ctrl+Y undo and redo form edits, saved database changes, model assignment and imports. Apply paint to a draft or variant before returning. Use the active editor’s history for subsequent changes. See [Model Editor and Miniature Painter](Miniature_Painter.md).
