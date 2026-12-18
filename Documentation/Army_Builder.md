# Army Builder

Open **Menu > Army Builder**. The desktop build reads the existing private schema v3 catalog. The `-army-builder` flag opens the builder directly. The two forces can be edited independently and saved through **Army library**. See [Army Persistence](Army_Persistence.md). Use the Allied and Enemy tabs, then add or replace a unit using the existing Unit Browser. Select a unit card to duplicate, remove or reorder it. **Edit pilot** is on the card. See [Pilot Customization](Pilot_Customization.md) for identity, portrait, Skill, SPA and command controls. A replacement retains the pilot, training and officer assignment if the new profile supports them. A duplicate creates a new pilot ID with the same customization and no officer role. Drafts may temporarily exceed a budget while editing. The validation panel blocks launch until both are legal.

The Army Builder shows four cards per row at 1920×1080 and fewer columns on narrower displays. Click a card's header to collapse or expand it. Use its checkbox or body to select it. Drag the miniature to rotate it. The three-line SUA area scrolls separately from the roster. Force, Unit and Support controls remain above the grid. The header shows adjusted PV against the cap and remaining BSP.

## Selection and deployment

- The historical default is year 3061 with a separate faction and 200 PV allowance per side. Both limits can be edited. Historical selection uses a positive native MUL faction/era listing, the chosen year and the configurable Phase 3B introduction cutoff. The catalog's historical evidence remains era-level.
- Each army records its selection mode. Sandbox waives historical, faction and introduction-cutoff checks. A blank PV field gives that side an unlimited allowance in sandbox. An entered budget is enforced by default. Switch that side’s **PV limit** to **planning target** to permit an overage while keeping the target and warning visible. Historical play always enforces its budget. Implementation and class locks still apply in both modes. Both sides must agree on selection mode for deployment, and historical sides must use the same battle year.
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
