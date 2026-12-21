# Campaign battles

Open a mercenary campaign, sign and reach a contract, and prepare the pending track in **Contracts**. Choose company units and an eligible temporary hire using the existing signed-roster, crew, Combat PV and capacity checks. The briefing shows the site, mission, known objectives, planetary conditions, deployment edges and turns, map seed, BSP and the command complication. The opposition comes from the era-legal validated catalog and the shared force generator. The procedural map is bounded and checked with the existing mission/deployment systems. A map or roster that the rules reject remains a pending campaign track.

The planetary adapter uses dated biome and climate facts, the atlas's existing temperature categories, supported atmosphere classes and actual gravity. Unavailable biome and gravity data use Grassland and 1 g. Unsupported atmospheric conditions do not acquire new tactical rules. Campaign rules and settings feed the same `BattleTurn`, generated map, unit placement, modifiers and BSP systems whether the player deploys or requests headless resolution. Headless play controls both sides through the existing AI. It does not create the battlefield scene or use audio.

## Checkpoints and results

- Use **Save campaign battle** or **Save and return to contracts** at a safe tactical boundary. Campaign autosaves are isolated from Skirmish/Sandbox. Reopen the saved company and pending Contracts track to resume or hand the saved battle to headless AI. The checkpoint retains the existing tactical graph, RNG, commands, armies, map, deployment, conditions and turn state. The envelope also checks company, track and seed. Older tactical save graphs may omit the explicitly optional new fields.
- A completed battle writes its immutable report before settlement. Closing and reopening the company then returns to result review. Unfinished, canceled, stalled or invalid automated results cannot pay. A canceled run leaves the existing checkpoint available. A fresh headless run without a checkpoint can be replayed from its prepared seed.
- Review actual score and objective completion, casualties, recoverable and permanent damage, and potential salvage. A player may allocate part of the combat pay to Skill training and pick a surviving eligible MVP. The preview uses the saved campaign RNG to forecast crew survival. Confirming applies the existing 7E, 7F and 7G rules within one atomic revision, including injuries and protected or permadeath commander settings. Repeating or reloading an already settled result cannot pay again.
- The track records potential salvage by stable variant, side, slot, Skill 4 printed PV, departure, cause and condition. Withdrawal and extraction do not create wrecks. Staged recoveries are not awarded. Contract salvage, Exchange and ransom remain Phase 7I.

## Command complications and limits

Contracts carry the p. 149 discriminator into play. Tactical effects cover woods exposure, adjacent home edge choice, opponent critical and initiative rerolls, turn-two infantry, era-legal ground support, predeployment sabotage, free Strike support and opponent initiative modifiers. The opposing AI uses its optional rerolls when doing so may improve the result. The 7G transaction continues to manage cargo pay, intervals with unavailable rearming and support reductions. Mission restrictions take precedence.

Independent uses the p. 149 1D6 complication die. With result 1, the player can keep the original terrain or cycle through four deterministic layouts in the briefing. Each layout can move up to the rolled number of individual woods, jungle or rough hexes onto clear terrain at the same elevation. The distance cap is the rolled inches divided by 2, rounded down. Roads, structures, bridge approaches, objectives, deployment positions and fieldworks are protected. The authored mission locations and deployment checks must still pass. A rejected layout or a one-inch roll keeps the original terrain. The selected map is shared by both play modes and captured in tactical saves.

After an eligible track, the employer purchase window uses one roll or three with complication 15. Each roll generates one persisted option from the employer table or the labeled era-legal native-catalog fallback. A restricted result can yield no option. The player confirms before results are revealed, buys each option at most once, and can leave options unused. Purchases respect existing equipment pricing, availability, Warchest Debt and cash constraints. The window closes at the next prepared deployment, when the month changes or when the company leaves the site. This is the digital interpretation for procedural contracts without a published contract-specific table.

Contracts exposes Workshop repairs, between-track treatment, monthly treatment planning and same-type replacement for temporary hires. Use an owned, intact, unassigned reserve outside signed or pending rosters. BattleMech and IndustrialMech count as Mechs for replacement. Other unit types match their registered class. The transfer and liability record commit together. Retention and release require applicable repairs, healing and replacement to be settled. The existing rates, downtime and reimbursement rules apply. Salvage distribution remains Phase 7I.

## Edge

Every eligible permanent pilot starts the sortie with their trained Edge budget. In Personnel, **Automated Edge** opts that pilot into spending on eligible reactions. With it off, the player can spend or pass in the tactical reaction panel or in a paused headless run. Both modes use the same reaction state. Checkpoints preserve the remaining budget and preference. Finish the current reaction before saving.

The standard reactions are +1 to one attack roll, reroll a harmful motive result and reroll a harmful critical. Spending adds a modifier to actual dice and cannot create a natural 12. MAR and Dual-Factor apply the +1 to a selected damage point. Dual-Factor keeps the shared pilot die. Marksman, Melee Specialist and Coolant Flush retain their tactical hooks.

Draconis Reach p. 166 governs the advanced reactions:

- Speed Demon adds 2 inches to Ground or 4 inches to Sprint. Nimble adds one TMM and permits paths through occupied enemy hexes, while destination occupancy and clearance remain authoritative. Nimble costs two Edge at sprinted TMM 3 or higher. The prompt is per movement mode. A spend affects only that mode this turn and immediately invalidates old route calculations.
- When a unit has declared both spotting and fire, Forward Observer is offered before resolution and removes the extra firing-spotter penalty for both attacks. The normal indirect-fire and movement penalties remain. This is implemented for indirect weapon fire.
- Patient reviews both targets of a split declaration before allocating either hit. One spend replaces each surviving attack's dice and preserves an intercepted attack. The same reactive reroll lock used for whole attacks applies to the split group. The prompt appears when at least one roll failed.
- Jumping Jack reduces a short-range jumping weapon penalty from +2 to +1. Assassin adds one to a conventional rear-arc weapon attack's damage rating. Both are offered before dice.
- Cautious offers a facing choice before either side declares its attacks. Automatic use turns toward the nearest enemy with LOS when that changes the facing.
- Protector and Bulwark prevent one point each before allocating conventional attack damage. Bulwark includes self-damage from physical attacks. Protector checks team, relative size and adjacency. The log retains the actual rolls and records the prevention separately.

Alternate-ammunition Assassin, artillery-specific rolls and spotting, damage redirected to external riders, separate Swarm retargets and non-Combat damage do not use these additional reactions.

The automated policy chooses the first eligible point, accepts applicable advanced opportunities and uses the largest legal coolant spend. It follows the same opportunities and rules as manual play.

## Sources

Local *Hot Spots: Draconis Reach* pp. 19–24, 26, 29–32, 35, 148–149, 156 and 166, official errata for pp. 29, 31–32, existing [campaign rules](Campaign_Rules.md), [contracts](Campaign_Contracts.md), [personnel](Campaign_Personnel.md), [Workshop](Campaign_Workshop.md) and [mission framework](Mission_Framework.md). The approved natural 10–12 Command Rights ruling supplies step 11 before the printed adjustments. [Official Draconis Reach errata thread](https://www.battletech.com/forums/index.php/topic,90893.msg2134065.html#msg2134065).
