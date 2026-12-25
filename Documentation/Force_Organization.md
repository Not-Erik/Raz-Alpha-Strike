# Phase 3G force organization and generation

## Shared scales

| Preset | Track PV per force | Contract PV per force | Track and Contract capacity per force | Default map | Track BSP base + max bonus |
| --- | ---: | ---: | ---: | --- | ---: |
| Scale 1 | 100 | 150 | 4 | Small | 5 + 10 |
| Scale 2 | 200 | 300 | 8 | Standard | 10 + 20 |
| Scale 3 | 300 | 450 | 12 | Large | 15 + 30 |

Capacity uses integer half-slots. Conventional infantry and battle armor cost one half-slot and every other unit costs two. This is the approved adaptation of the printed three units per scale and infantry pairing. Each force calculates its Track BSP as `5 × scale + min(10 × scale, floor(max(0, Track PV limit − deployed PV) / 3))`. When battlefield support is disabled, preset BSP is zero. If edited units leave insufficient BSP for existing reservations, validation flags them and the reservations can be refunded. The draft retains all units and reservations when changes put either force over a limit. See [Campaign Rules](Campaign_Rules.md#scale-and-deployment) for roster selection and the Track scale limit.

Custom remains the initial selection for continuity with existing Armies. Custom retains the PV cap, sandbox PV enforcement choice and the force's existing BSP setting. An optional shared Custom capacity accepts whole or half slots. Presets enforce their Track PV and capacity even with historical filtering off. Both forces use the shared map override when selected. An automatic Custom map still fits the larger roster. The saved force retains scale metadata. Loading into the Army Builder uses the current shared battle settings, as with year and PV previously. `ForceScaleDefinition` exposes separate Track and Contract values for future use.

## Organizational groups

Force options → Organization adds optional Lance, Star, Level II or Custom groups. Each group header shows a role, actual and preferred count, PV and used capacity. Click to collapse. Edit the name, preferred size or role, or remove the group and leave its units ungrouped. Drag the header to reorder groups. Drag cards or catalog variants onto a group header or between its members. Cross-force transfers retain unit and pilot IDs and use the receiving group. Dropping at Ungrouped clears membership.

Auto-group supplies Lance, Star or Level II defaults according to faction and uses compatible movement and complementary roles to select members. A Custom template sets the preferred group size. Group sizes are planning targets and do not restrict group membership or add Formation rules, bonuses or activation effects. The frozen battle setup carries group IDs, roles and membership for future coordination. Organizational edits do not rewrite deployment order unless a unit is reordered through the existing roster operation.

## Force generator

Purpose choices are Random, Raider, Standard and Garrison. Experience choices are Random, Militia, Regular and Veteran. Composition choices are Random, BattleMech only, Combined arms and Conventional. Opposing-force tables from both Hot Spots books inform composition, while generated rosters draw from the eligible catalog pool.

The preview supports purpose, experience, composition, type and size filters, PV target, unit count, skill override, pilot randomization and optional SPAs. Raider favors mobility. Garrison favors defensive and support profiles. Militia, Regular and Veteran map to prototype Skills 5, 4 and 3 when Skill is left on Auto. A numeric Skill overrides the preset. BattleMech only restricts to BattleMechs. Conventional uses vehicles, VTOL and infantry types. Combined arms requires at least one BattleMech and one conventional unit. Random explores feasible mixes and can include IndustrialMechs. New drafts default to Regular/Skill 4. The generator uses the selected force's faction and year when historical filtering is on, and the configured introduction cutoff through 3061 and implementation locks in all modes. The existing unpriced generic infantry remains unavailable for purchase and generation. Published opposing-force rosters and later-introduced units are never imported by this feature.

The pure `ForceRosterGenerator` accepts an eligible profile pool and a seeded random source. It reserves the cheapest affordable completion for the remaining PV, exact headcount, weighted capacity and composition requirements. It scores at most 36 candidates, or 20 for more than 24 units, removes duplicate variant multisets and draws from up to eight candidates close to the best score. Default normalized weights in `ForceCohesion.json` are roles 25%, movement 20%, range 20%, SUA synergy 15%, faction doctrine 10% and PV efficiency 10%. Compatible infantry carriers, spotters paired with indirect fire, and offensive/defensive pairing improve the synergy term. Faction doctrine and force-purpose effects are configurable prototype selection heuristics. Pilot IDs remain fresh on generation even when the roster and pilot choices repeat from a seed.

Shuffle opens the preview and asks before replacing an existing roster. Dice uses that force's last successful preview settings during the Army Builder session and offers Undo. Preview and application preserve group definitions, existing support reservations and the other force. Generated units begin ungrouped and can be organized through Force options.

## Source precedence and Phase 7

- The local *Hot Spots: Draconis Reach* pp. 18, 26 and 36 cover Track and Contract scales, contract roster selection and Track BSP. Its opposing force guidance and tables on pp. 186–200 inform the generation categories. The local *Hot Spots: Hinterlands* p. 31 and pp. 137–151 provide earlier scale and opposing force context, with v2.41 p. 9 covering force-type and experience corrections. See [Campaign Rules](Campaign_Rules.md) for source precedence. [Official Draconis Reach errata thread](https://www.battletech.com/forums/index.php?msg=2134065) · [Hinterlands v2.41](https://battletech.com/wp-content/uploads/2025/09/Hot-Spots-Hinterlands-2025-08-25-v2.41.pdf)
- The *Hinterlands Supplemental* pp. 1–5 informs the Lyran and Hell’s Horses doctrine examples and mixed equipment. Its purchases, parent commands and later-era rosters belong to campaign review. [Hinterlands Supplemental](https://drive.google.com/file/d/1ckwTl9RGPJcdklOsBa9kRtyugI7FRnOY/view)
- The shared 4/8/12 capacity and Small/Standard/Large defaults are project adaptations. The [normal battlefield population limit](Game_Design.md#06--skirmish-and-sandbox) is separate from weighted capacity. See the [Phase 7 source review](Campaign_Rules.md#phase-7-source-review) for remaining campaign questions.
