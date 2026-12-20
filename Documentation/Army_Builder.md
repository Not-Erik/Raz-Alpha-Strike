# Army Builder

Phase 3G adds [shared scale controls, explicit groups and force generation](Force_Organization.md). Custom retains the earlier PV and BSP workflow.

Open **Menu > Army Builder** or start the game with `-army-builder`. The left column contains battle configuration and the virtualized Unit Browser. **Filters** opens the complete search and sort controls. Expand a chassis to expose its variants. Set a faction and open **Force options** in its own column. BLUFOR and REDFOR each have a separate scrolling roster, editable name, PV meter, BSP total, Save and Load. Click the green, amber or red validation icon to inspect that force’s messages. See [Army Persistence](Army_Persistence.md).

- Drag a variant into a force to add it at the insertion line. New pilots receive a randomized name, callsign and compatible appearance at Skill 4 with no SPA. The receiving force’s restrictions determine whether the drop is legal.
- Drag a card’s title to reorder it or transfer it to the other force. Transfer preserves the unit and pilot IDs, customization, role and fitted ammunition when eligible. Drag outside both forces to remove the unit. **Undo** restores the last removed unit to its original force. Escape or right-click cancels a drag. Hover near a roster edge while dragging to scroll.
- Clicking the title toggles the card without changing selection. Select using the checkbox or card body. Drag the miniature to orbit it. Each expanded card has compact armor and structure tracks in the statistics column, with SPA and a separate three-line SUA scroll area alongside.
- Click the pilot name or pencil to edit the pilot. To duplicate a unit or fit its ammunition, select it and open **Force options > Selected unit options**. To replace a unit, select a browser variant before choosing its replacement there. A compatible replacement keeps the pilot and officer assignment. A duplicate creates a new pilot ID and clears the officer role.

## Selection and deployment

- Year 3061 and 200 PV per force are the defaults. The shared configuration sets the battle year, PV cap, selection mode and PV enforcement for both forces. **Battle rules** edits the same next-battle options as the main menu. Faction, organization, command abilities and BSP are set in each force’s column. New forces start with Mercenary. Loaded forces keep their saved faction.
- The shared browser retains unavailable variants as grey rows with lock reasons on hover. Turn on **Hide illegal units** beside **Filters** to hide variants unavailable to both forces. It starts off, and resetting browser filters turns it off. A variant available to either force can be dragged. A variant unavailable to both has no active drop target. Historical eligibility checks the receiving faction’s native era listing, the battle year and the configured introduction cutoff. The faction picker requires evidence of activity in the battle year. The Mercenary list uses direct native listings in that era for units introduced by the selected year, since it has no polity dates. Inactive or unverified saved factions remain visible for review and block historical deployment. Unit availability remains era-level.
- Sandbox drops the year, faction and introduction-cutoff filters while retaining implementation and class locks. A blank PV cap gives both forces an unlimited allowance in sandbox. A cap is enforced by default. Set **PV planning target** to allow overage with a warning. Historical play always enforces its cap.
- Constructed battles use the existing turn controller and a clear test battlefield. Map size grows to fit both forces, with four rows reserved at each assigned home edge. The configured attack method, Pilot Abilities, Optional Rules and support settings are captured when the battle launches. Restart reuses a frozen snapshot so roster edits apply only to a later launch.
- Optional Lance, ’Mech Star and Level II group labels follow the published four-, five- and six-unit organization sizes. Mixed ’Mech Star groups use neutral labels. The project design excludes required formations, composition constraints, bonuses and initiative changes based on formations. Roster order determines groups and deployment order.

## Budgets and command

| Item | Phase 3D treatment | Rule basis |
| --- | --- | --- |
| Combat PV | Printed Skill 4 PV selects the published band for every step. Improved Skill raises the price, reduced Skill lowers it, and the minimum is 1 PV. Canonical cards stay unchanged. | AS:CE p. 29, pp. 110–111 |
| SPA | Assign supported abilities to individual crew. The cost counts against the Skill-based SPA limit and never increases Combat PV. The small-game density recommendation is a warning because formation bonuses are excluded. | AS:CE p. 92 and p. 112, v7.02 pp. 19–20 |
| SCA | The existing scenario-appropriate SCA subset uses the rounded force average Skill and the assignment slots. One commander plus eligible deputies, within one key officer per six units or fraction. Select Tactical Genius only for the commander. The force-level slots do not consume PV. | AS:CE p. 102 and p. 112, v7.02 pp. 20–21 |
| Organization | Group labels have administrative meaning. Formation-specific requirements and free SPAs remain outside the approved design. | AS:CE pp. 111–113 and 116–121, v7.02 pp. 21–22 |
| BSP | Choose 0, 5, 12, 20 or 35 BSP per side and reserve supported items at their existing fractional or whole BSP cost. Reservations carry into normal pre-initiative setup. Mine placements still happen on the battlefield. BSP never reduces Combat PV allowance. | AS:CE pp. 54–56 and v7.02 pp. 11–12 |

BSP purchases remain editable during the existing on-board support setup before each side locks in. The Army Builder uses the current battle-rule toggles in Menu. Campaign equipment SP, pilot EPV and campaign support procurement are separate systems.

## Current scope

Generic infantry still uses a prototype with no verified base PV and cannot be priced or added. Regional Specialization requires an authored scenario region and is absent from the generic builder. Catalog profiles retain their existing battlefield model/placeholder mappings. C3 network assignment and campaign progression remain separate work.

## Earlier random-force workflow

The current generator adds purpose, experience, composition and cohesion scoring to this workflow. See [Force organization and generation](Force_Organization.md#force-generator).

The shuffle button beside each force name opens a preview for that force. Set a PV ceiling, exact unit count, skill, unit classes and size weights. A weight of zero excludes that size. The generator chooses among eligible variants and reserves enough PV to fill the remaining slots. It may finish under the ceiling. Historical mode uses the selected faction and year. Implementation locks apply in every mode.

Random pilots receive compatible portraits, with optional eligible SPAs when the battle enables them. The preview leaves both armies unchanged. Using it to replace an existing roster requires confirmation. Force name, faction, support and shared battle settings remain in place.

Open [Skirmish or Sandbox](Skirmish_and_Sandbox.md) for the battle-mode setup, map sources, Quick Battle and independent Sandbox restrictions.
