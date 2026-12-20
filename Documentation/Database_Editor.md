# Database Editor

Open **Menu → Database Editor**. Search by display name or stable ID. The left column switches between units, chassis, factions, pilots, terrain, objects, battlefield support and objective assets. Select an entry, then edit its JSON properties in the center. **Validate** checks the proposed change. **Save** applies it to future setups. **Disable** stages a reversible restriction. **Restore** removes the local override and model assignment for an original entry.

- Unit editors use the existing profile adapter. Imported identity, era and implementation locks are protected. Duplicating an imported unit retains its source ID and inherits its abilities and limits. Custom units require a compatible chassis and explicit introduction year. They carry no source faction evidence and are available in unrestricted selection.
- Faction display names and availability for selection can be overridden locally. Custom factions are sandbox choices. Historical identity, dates and source faction evidence stay fixed.
- Pilot presets use the army pilot schema. Copy a preset into a roster pilot in the existing pilot editor. The roster identity is retained and normal SPA eligibility still applies on confirmation.
- Terrain and object presets reuse registered terrain and object IDs. The map palette reads local names, colors and enabled status. Hex terrain rules, geometry and footprints stay with the original IDs. Native terrain color overrides apply with the next map.
- Battlefield support presets reserve implemented support at its official cost. Disabling a support type blocks new reservations and deployment with the reservation still in a force.
- Objective asset presets supply structure, cargo and visibility defaults to the existing objective site tools. Placed sites retain their own settings.

The file is `Application.persistentDataPath/Database/Overrides.json`. Use `-database-overrides <path>` for a separate test file. Version 1 stores category/ID overrides and model bindings, with the original MekBay data unchanged. Export writes a new file and refuses replacements. Import validates a merge by category and ID. These files contain references and properties. Keep MekBay-derived exports and private artwork local.

The model list is flat and searchable. Drag to rotate the preview and scroll to zoom. **Use model** saves a choice at the current scope. **Automatic** removes that choice. Precedence is individual Army Builder unit, database variant, chassis, then automatic resolution. Missing models use an existing fallback or proxy without dropping the saved reference. External content still requires local registration.

See [Model Editor and Miniature Painter](Miniature_Painter.md).
