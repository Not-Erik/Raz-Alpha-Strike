# Phase 3E pilot customization

New units in the Army Builder receive a compatible randomized appearance, name and callsign at Skill 4 with no SPA. Click a card’s pilot name or pencil to open the pilot editor. Adjust name, callsign, Skill (0–7), portrait, supported Special Pilot Abilities (SPA) or officer role. On the Commander, the command picker edits the force’s Special Command Abilities (SCA). The name, callsign, appearance and SPA controls have individual shuffle buttons. The shuffle beside the top-right X randomizes identity, appearance, skill and eligible SPA together. It preserves the pilot ID and officer role. The amber check validates and applies the draft. The white X and Escape discard it.

| Rule | Implementation and authority |
| --- | --- |
| Skill and Combat PV | AS:CE p. 29 and pp. 110–111. The printed PV band is used for every Skill step. The editor and roster show adjusted PV. |
| SPA eligibility and cost | AS:CE p. 92 and pp. 94–101, particularly the table on p. 96 and Jumping Jack on p. 97, with v7.02 pp. 19–21 and the replacement Special Pilot Abilities Table. Existing unit, Skill, count, point and combination limits apply. Lucky and Float Like a Butterfly can be assigned with one to four charges, subject to the training budget. SPA points are separate from Combat PV. See the [SPA matrix](Action_Audit.md#phase-2f2-spa-matrix) for implemented effects and restrictions. |
| Officer and SCA eligibility | AS:CE pp. 100, 102 and 112 and v7.02 pp. 20–21. Tactical Genius is commander-only. Force SCA slots come from rounded average Skill with the existing specialization exception. One key officer per six units or fraction. SCA slots are separate from Combat PV. Regional Specialization still requires an authored region. |

The simulation snapshots crew identity separately from the variant. The same catalog variant can field multiple pilots, and Skill and supported SPA are projected into the battle definition without modifying the printed card. Replacing a unit retains its assigned pilot if the training remains legal. Duplicating creates a new pilot ID and copies the customization without the officer role. A duplicate trained in Tactical Genius requires reassignment or removal of that SPA before deployment. Restart uses the original battle snapshot. [Army Persistence](Army_Persistence.md) stores the assignment with its stable crew ID. Campaign advancement and pilot training progression remain deferred.

## Portrait collection

The supplied Alpha Strike pilot portrait collection v1.0 provides 108 selectable variants, 110 full-canvas sprites and 110 matching RGB masks. The editor uses the catalog’s compatibility and layer order. A saved cap or helmet can hide hair, glasses, cybernetics and facial details while leaving the selected assets and colors in the pilot’s appearance. Removing the headgear restores those details. Rear hair is resolved from the chosen front layer.

The appearance editor exposes skin, the two screen-relative irises, three hair colors, two clothing colors and two helmet colors. Eyebrows and facial hair use primary hair color. Portraits share a square frame with `#202024` graphite. The full layered composition occupies 73% of the frame width and height, aligned at the bottom. Modern appearances use the existing saved layer/variant/color records. Legacy saves map recognized choices to compatible modular equivalents on load. The old single iris tint is copied to both iris controls. Hair and clothing colors carry across their corresponding channels, and the background becomes graphite. There is no direct replacement for the old headset. Unrecognized records remain in the data. Cancel and closing the editor do not rewrite army files. The old atlas is absent from the player’s selectable assets.

Extract the supplied archive into `Library/PortraitCollectionSource` and run **AlphaStrike > Import Pilot Portrait Collection** in Unity. The importer copies the catalog, shader and art under `Assets/Battlefield/Presentation/Resources/AlphaStrikePortraitCollection`. It preserves the 512px canvas and pivot, imports base art in sRGB and RGB masks in linear color, and disables mipmaps and independent packing. The source archive and reference sheets stay outside the build. The supplied assets have no redistribution notice and stay local. Windows builds report an incomplete portrait import before packaging.

URP composites each distinct visible appearance to a reusable 256px texture. The HUD, roster cards and pilot editor each draw one image per portrait. The renderer limits unused composites and loaded source textures. Android performance still needs device profiling.

Army card thumbnails use an aspect-preserving crop that shows the head and upper clothing, with mipmaps for small displays. Random appearances weight primary hair color with the skin palette and usually match the hair accents. Every palette choice remains possible in random generation and available in the manual editor.

## Procedural identity and origin

New pilots store the force’s faction as their faction of origin. This field is editable on the pilot sheet and independent of the army’s employer or roster faction. Known catalog labels resolve to stable faction IDs. Custom text is accepted. Existing pilots with an unspecified origin keep it until edited. Saving, transferring, duplicating, changing skill and portrait migration preserve origin and the generated cultural pool.

The generator selects a fictional cultural background first. It then chooses the naming pool from that background, the origin faction's configured blend, or the unrestricted pool. Appearance stays linked to the chosen fictional background even when the name comes from another pool. All skin and hair colors remain available to each background. Palette weights and faction blends are project gameplay settings. The individual name and appearance shuffles reuse the background. The global shuffle draws a new background and keeps the origin tag. Manual editing is unrestricted.

[Name sources, weights and regeneration](Pilot_Name_Data.md).
