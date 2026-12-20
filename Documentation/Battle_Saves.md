# Battle saves

Open **Menu → Battle saves** in an ongoing Skirmish, Sandbox or mission battle. Enter a slot name and choose **Save battle**. Reusing a name asks for confirmation. Each listed slot can be loaded or deleted. **Continue** opens the newest slot. A failed load leaves both the current battle and the slot available for recovery.

Autosave is enabled by default and writes one rolling slot at the first safe point of each new turn. Toggle it in **Battle saves**. Saves are available between confirmed gameplay commands. Reactions, active dismounts, physical approach commitments, unfinished movement gestures, and active presentation animations must finish first. Temporary targeting previews are discarded on resume.

Version 1 files are local under the game's persistent data directory in **Battles**. The snapshot retains the authoritative map, units, pilot and visual IDs, queued effects, mission data, reserve slots and command assignments, and the three seeded dice streams. Resuming rebuilds the battlefield views and reconnects simulation events. AI playback and mission coordination state resume with the battle. The recent log keeps up to 256 entries.

Writes use the army library's atomic replacement routine. A checksum detects file damage, and the reader rejects unknown versions and incompatible state layouts. Terrain IDs must exist locally. Missing assigned models use the existing visual fallback. Paint and model assets remain separate, resolved locally by ID. Army and scenario file formats remain available for their existing workflows.

Automated tests compare uninterrupted and resumed battles for Retreat, Objective Raid and Pushback across Standard, MAR and Dual-Factor. The menu test covers a real save and load, overwrite confirmation, corrupt-slot preservation and deletion.
