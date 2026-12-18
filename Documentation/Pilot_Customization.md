# Phase 3E pilot customization

New units in the Army Builder receive a compatible randomized appearance, name and callsign at Skill 4 with no SPA. Click a card’s pilot name or pencil to open the pilot editor. Adjust name, callsign, Skill (0–7), portrait, supported Special Pilot Abilities (SPA) or officer role. On the Commander, the command picker edits the force’s Special Command Abilities (SCA). The name, callsign, appearance and SPA controls have individual shuffle buttons. The shuffle beside the top-right X randomizes identity, appearance, skill and eligible SPA together. It preserves the pilot ID and officer role. The amber check validates and applies the draft. The white X and Escape discard it.

| Rule | Implementation and authority |
| --- | --- |
| Skill and Combat PV | AS:CE p. 29 and pp. 110–111. The printed PV band is used for every Skill step. The editor and roster show adjusted PV. |
| SPA eligibility and cost | AS:CE p. 92 and pp. 94–101, particularly the table on p. 96 and Jumping Jack on p. 97, with v7.02 pp. 19–21 and the replacement Special Pilot Abilities Table. Existing unit, Skill, count, point and combination limits apply. Lucky and Float Like a Butterfly can be assigned with one to four charges, subject to the training budget. SPA points are separate from Combat PV. See the [SPA matrix](Action_Audit.md#phase-2f2-spa-matrix) for implemented effects and restrictions. |
| Officer and SCA eligibility | AS:CE pp. 100, 102 and 112 and v7.02 pp. 20–21. Tactical Genius is commander-only. Force SCA slots come from rounded average Skill with the existing specialization exception. One key officer per six units or fraction. SCA slots are separate from Combat PV. Regional Specialization still requires an authored region. |

The simulation snapshots crew identity separately from the variant. The same catalog variant can field multiple pilots, and Skill and supported SPA are projected into the battle definition without modifying the printed card. Replacing a unit retains its assigned pilot if the training remains legal. Duplicating creates a new pilot ID and copies the customization without the officer role. A duplicate trained in Tactical Genius requires reassignment or removal of that SPA before deployment. Restart uses the original battle snapshot. [Army Persistence](Army_Persistence.md) stores the assignment with its stable crew ID. Campaign advancement and pilot training progression remain deferred.

## Portrait assets

The original placeholder portraits use layered grayscale artwork with runtime tints, native Unity sprite images and square framing. `Assets/Battlefield/Presentation/Resources/PilotPortraits/PortraitCatalog.json` defines compositing order, variants, color keys and compatibility.

- The default layers are background, clothing, face, skin, eyes, hair, facial hair and accessories.
- Each layer has a stable `id`, a visible `label`, a palette of color IDs and an ordered list of variants. Keep IDs stable when replacing artwork. For a blank optional variant, omit the sprite and set `tile` to `-1`.
- A variant can reference a native imported Unity Sprite via a case-matching `sprite` key relative to a Resources directory, with no file extension. The placeholder atlas instead uses a zero-based `tile`, counted from the top-left row by row. New layers and variants can be registered in the manifest without C# changes. Provide square art, with transparency outside the layer silhouette. Use neutral artwork where recoloring is offered.
- A variant can add `provides` tags and require or exclude tags declared by preceding layers. The first compatible variant is the fallback. The editor and random generator use the same compatibility checks. Replacement art should preserve tag and palette meanings.
- The build includes only original placeholder art. The private MekBay catalog and private miniature assets keep their existing handling.
