# Skirmish and Sandbox

Open **Menu → Skirmish** or **Menu → Sandbox**. Both use the Army Builder. BLUFOR starts in player control and REDFOR starts at Normal AI difficulty. Use **Battle control** to switch sides, configure each AI difficulty and set the battle seed. With two AI sides, choose Visual or Accelerated playback. Sandbox also allows manual control of both sides. The separate Army Builder menu remains available for existing workflows and headless testing.

1. Select any of the 18 mission templates or choose **Random mission**. Use the mission roles control to select the attacker, open the briefing, or set the layout seed.
2. Pick **Handcrafted mission terrain**, **Classic battlefield**, a procedural recipe, or a saved custom map. Use the map-size selector for the first and third options. Saved maps retain their own dimensions and logical terrain.
3. Load named armies, drag catalog units into either force, or use each force's existing generator. Pilot editing, unit paint, model overrides, organization and BSP use the existing force tools.
4. Select **Start battle** to validate both forces and open the mission briefing. Review deployment, public objectives, VP, exits and any route warnings. Select **Deploy**.
5. At the results screen, **Rematch** reuses the frozen map, forces, rule toggles and battle seed. **Edit Setup** reopens the current mode or the active authored scenario. **Return to Menu** opens the main menu.

## Skirmish

Scales 1, 2 and 3 enforce the existing weighted capacities, Track PV limits and BSP formulas. Historical checks require evidence for both the selected year and each force's faction. Quick Battle uses the battle seed to select a mission, roles, map recipe and eligible rosters. It checks a bounded set of templates, asks before replacing existing drafts, and opens the same briefing. Preset mission deadlines and scoring follow the selected template.

## Sandbox

Use **Restrictions** to configure four independent checks. Historical year applies the existing introduction cutoff and era evidence. Faction availability checks the selected faction in the configured year when both checks are enabled. With only faction enabled, eligibility requires documented membership in at least one era. PV and weighted capacity can be enforced separately. Set shared limits above the browser and optional per-force overrides through **Force options → PV and capacity overrides**. Each force also has its own BSP allowance.

Set the turn limit and victory points in the mission parameters. Use **Custom scenario** to carry the current board, forces, restrictions and seeds into the Scenario Editor for manual deployment, reinforcements, extraction and custom objectives. Authored scenarios use the existing Scenario Editor save and playtest commands. Leaving the editor returns to the Sandbox setup.

Both modes enforce implementation eligibility, legal deployment and the 48-unit total safety limit. The selected mission can impose additional composition rules. The known Retreat imbalance remains open.

## Setup persistence

Each mode stores a separate version 1 JSON draft under **BattleSetups** in the game's persistent data directory when returning from setup or deploying. A draft includes both forces, stable pilot and variant IDs, rules, restrictions, mission, seeds, and the generated recipe or custom map snapshot. Saved armies remain separate. Unsupported or unreadable setup files are preserved. Use Scenario Editor saves for authored deployment and objectives.
