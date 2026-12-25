# Campaign rules

This is the authoritative campaign specification. Explicit project adaptations take precedence, then *Hot Spots: Draconis Reach* with applicable errata, then *Hot Spots: Hinterlands* and its Supplemental for gaps. AS:CE and its errata govern tactical rules. See the linked milestone notes for implemented coverage and open items.

## 7A · Strategic map

Preserve the optimized 10-LY flat-top Terra-centered map with one named system per occupied hex, historical ownership, continuous political territories and external restricted data. Astronomical coordinates determine eligibility for 30-LY jumps and all authoritative routing. Connectors participate in routing without occupying visible hexes. The configurable campaign start cutoff defaults through 3061 while later historical dates remain browsable. See [Strategic Map](Strategic_Map.md).

## 7B · Architecture and monthly calendar

Use versioned campaign snapshots, stable IDs, deterministic saved RNG, persistent event history and explicit migration. Campaign saves reference external catalog assets. The calendar advances by whole months. Several independently identified tracks can take place within a month. No daily simulation.

Advance Month previews cash income, expenses and balance, activities completing, and required unresolved actions. Confirmation commits the entire projected revision once. Ongoing travel, repairs, recovery, contract progression and market refresh can be scheduled concurrently. Phase 7B provides the deterministic scheduler, financial postings, pending-action gate and state extension points. Later milestones supply the rules that calculate those entries, generate markets, resolve battles and progress characters. See [Campaign Calendar](Campaign_Calendar.md).

One SP equals 10,000 C-Bills. Player-facing economy and persisted monetary amounts use integer C-Bills. Tracked transportation costs `(50 + 50 × jumps) × Contract Scale × 10,000` C-Bills, with no interstellar charge at zero jumps. A confirmed trip posts the one-time charge and adds `floor(jumps / 4)` separate months. Trips with zero additional months arrive in the current month. This follows *Draconis Reach* p. 26 (PDF p. 28). The separate *Hinterlands* p. 18 (PDF p. 20) travel estimate and the provisional estimate in days remain atlas references. Employer transportation terms, reimbursement and Warchest Debt are applied in their own phases.

## 7C · Creation

Choose a mercenary or military career. Mercenary allegiance is fixed. Choose Random or a historical territory with an eligible medium or larger hiring hall. Officers choose a historically eligible military faction and receive a starting world within its territory. Resolve the planet once before assembling the roster. Use the host territory for mercenary equipment and military allegiance for officer equipment. Pilot birth factions are independent of both. Customize a deployable commander with a portrait and persistent birth faction. Protected commanders convert a death to an injury. Permadeath ends the campaign on commander death.

The configurable starting treasury defaults to 30,000,000 C-Bills. Start at Scale 1, with General Reputation +1, affiliated faction +1 and other factions at 0. Assemble the starting force manually or with cohesive random generation under a separate 100 Combat PV budget. Unused starting PV has no cash value. An optional era-wide pool overrides starting faction equipment restrictions only. Historical year eligibility and implementation locks still apply.
See [Campaign Creation](Campaign_Creation.md) for the roster, dated opening location and save flow.

## 7D · Economy

- Equipment EPV is official Skill 7 PV. Pilot EPV for Skills 7 through 0 is 0, 2, 4, 6, 12, 18, 24, 30. Equipment and pilots are owned separately. Pilots are ineligible for resale.
- Purchase and recruitment cost 500,000 C-Bills per EPV. Normal equipment resale earns 250,000 per equipment EPV and requires prior repair. Monthly maintenance is 60,000 per EPV for all owned equipment and permanent personnel, including reserves. Nominal contract base pay is 5,000,000 per month × Contract Scale, adjusted by negotiated terms.
- Seeded monthly markets use verified database rarity, historical legality, faction reputation, planetary technology, local production and salvage. Wealth and population influence stock. Preserve provenance and missing data. Sparse strategic facility facts do not establish a market or service entitlement.
- Keep voluntary mercenary loans separate from Warchest Debt. The approved loan terms are up to 20,000,000 C-Bills × Scale, 20% one-time interest, 12 monthly installments, early and partial payments, and one outstanding loan. Require General Reputation +1, affiliated-faction standing +1, and nonnegative lender standing. Default costs −1 General and −1 lender standing and blocks new loans until the outstanding balance is paid.
- Warchest Debt funds maintenance and transportation. Mandatory repayment takes priority and uses at least half of applicable incoming funds. Debt cannot finance voluntary loan payments. Apply the six-month rules, temporary command downgrade and official one-track skip per debt episode.
- Military procurement gives one faction purchase roll per month. Rank 2+ may adjust each purchase-table die by ±1 within die bounds. If a published result is unavailable or no table applies, use the approved labeled fallback from the faction’s era-legal implemented catalog. See [Campaign Economy](Campaign_Economy.md).

## 7E · Personnel

All permanent pilots can progress. Adopt *Draconis Reach* combat-pay allocation, MVP bonus, cumulative Skill training, Edge, injuries, survival and temporary hires. Authoritative tables and errata override conflicting examples. Keep skill-adjusted Combat PV and pilot EPV. Automated Edge use is optional. Preserve portrait, identity, birth faction, current allegiance and service history.

Allow paid training outside combat, trainable SPAs and escalating SCA training. Use one active SCA per battle and the official initiative compensation. Formation training and bonuses remain excluded. Skill 7→6, 6→5 and 5→4 cost 50, 100 and 200 SP respectively. At Skill 4 and better, use the Draconis Reach cumulative table. Keep separate crew specialties for Mechs, ground vehicles, VTOLs, infantry and Battle Armor. Battle Armor retains the published half-rate progression and combat-pay shares.

Preserve one wound healed between tracks and two per month. Temporary hires require explicit contract-authored quotes, cover supported profiles and obey normal deployment limits. Settle hire damage, wounds and equipment loss under Draconis Reach p. 29 using the standard Workshop and treatment rates and a same-type transfer. See [Campaign Personnel](Campaign_Personnel.md) and the [battle follow-up](Campaign_Battles.md#command-complications-and-limits).

## 7F · Maintenance

Use the highest applicable repair category only. Multiply tonnage by 5,000 C-Bills for armor, 20,000 for structure or criticals, 30,000 for crippled units, or 50,000 for recoverable destroyed units. Apply Clan or mixed technology ×1.5 and vehicles or battle armor ×0.5, rounding up in SP after each applied modifier before converting to C-Bills. Motive damage alone uses the armor category. Preserve official recovery eligibility.

Armor repairs, rearming, Omni reconfiguration and non-crippling Omni structural or critical repairs fit between tracks. Other repairs, conventional refits and applicable injury recovery take one month. Standard reloads cost 20 SP and alternate loads cost 100 SP each, following the Alpha Strike rearming section. An unrearmed non-ENE unit loses one weapon damage per bracket and its weapon- and ammunition-based SUAs. Physical attacks are unaffected. Contract support reimburses eligible contract-incurred costs only.

Omni reconfiguration costs tonnage × 5,000 C-Bills. A conventional same-chassis refit costs 25% of the current variant’s EPV purchase price plus any positive difference to the replacement variant’s EPV purchase price. Both require a fully repaired unit, historical eligibility and compatible crew. Conventional refits require a suitable facility. Where explicit facility evidence is absent, both planetary technology and industry must be at least 3/5 using non-procedural data. Unknown ratings do not qualify. Contract-authored facility terms may qualify. Preserve unit, pilot and history through all refits. See [Campaign Workshop](Campaign_Workshop.md) for implementation and integration boundaries.

## 7G · Contracts and reputation

Use *Draconis Reach* generation, duration, track intensity, negotiation, payments, complications, command rights, support and reputation. Generate era-appropriate employers and opportunities primarily within four jumps. Ordinary systems and E–F hiring halls offer one contract per month, C–D halls offer two, and A–B halls offer three. Hiring halls also provide official service discounts. Preserve the approved 80% maintenance discount outside contracts for up to six months, reset after three consecutive months at normal maintenance.

Track general professional reputation and per-faction political reputation independently. Both are persistent and uncapped, with no passive decay or allied propagation. Negotiation uses General Reputation steps up to twice contract scale, with at most scale steps per term and at most two exchanges of two steps for one. Reputation is not consumed or pooled.

- Successful contract: General +1, employer +1, enemy −1. Ordinary defeat, draw and individual battles do not apply standing changes by themselves. Emergency termination and excessive unauthorized destruction each give General and employer −1. Breach gives General −3 and employer −3. Prolonged debt gives General −1 per six months.
- Faction standing gates: ≤−10 closes purchases/contracts, −9 through −5 allows basic stock at +50%, −4 through −1 restricted at +25%, 0 normal, +1 through +4 standard at −5%, +5 through +9 advanced at −10%, and ≥+10 full historical availability at −15%. Strategic travel remains unrestricted by standing.
- Contract success normally requires a majority of successful tracks. Peaceful completed garrison duty succeeds. Combat pay per Track Scale is 0 for breach or a track with neither objective success nor qualifying losses, 2,500,000 C-Bills for eligible unsuccessful tracks, 5,000,000 for success, and 7,500,000 for the all-objectives outcome. Apply the single-objective condition from Draconis Reach p. 26 and award only the highest applicable tier. Keep the eleven approved procedural mission archetypes and their variations.
- Integrated command assigns missions/deployment with frequent additional orders. House command assigns missions/deployment with moderate additional orders. Liaison allows limited choice with occasional orders. Independent allows all legal choices without command-imposed additional orders. Scenario restrictions take precedence. All command terms retain legal unit selection and tactical control. Use official withdrawal, debt skipping and termination rather than custom refusals or postponements.
- Straight support covers the agreed repair, healing and rearming percentage. Battle support covers all eligible repairs and the stated share of permanent loss using equipment base EPV purchase price. Only contract-incurred damage and loss qualify. Apply official transportation reimbursement.

### Scale and deployment

Use skill-adjusted Combat PV. Scale 1/2/3 Track limits are 100/200/300 PV, Contract limits 150/300/450 PV, and weighted capacities 4/8/12. Infantry and battle armor cost half a slot. Choose the contract roster at acceptance. Units outside it remain company property and are unavailable for its tracks. Track scale cannot exceed Contract Scale. Ownership is unlimited, scale progression is voluntary, and map presets remain overridable.

For the garrison intensity roll, 10 schedules four tracks and 11–12 schedule five. For the Draconis Reach p. 144 Command Rights table, a natural 10–12 starts at Independent (step 11) before employer and mission modifiers. See [Campaign Contracts](Campaign_Contracts.md) for the implemented contract lifecycle and the 7H integration boundary.

Use [shared scale and Track BSP rules](Force_Organization.md#shared-scales). Mission support may add scenario-specific allowances. Purchased support remains provisional at 250,000 C-Bills per BSP, capped at ten purchased BSP per scale per battle, with unused purchased BSP expiring after battle. Resolve its interaction with the Track allowance before enabling purchases. Emergency termination below two-thirds of Contract Scale Combat PV counts surviving eligible company units, including reserves. Verify contract roster amendment timing against applicable errata before adding that operation.

## 7H · Battle integration

Reuse mission templates, map generation, legal force selection and tactical rules. Planetary biomes and environmental conditions inform battlefields. Manual and auto-resolved battles use the same simulation rules through the existing headless AI. Commit results once, including damage, casualties, pay, ammunition and progression. Save potential salvage for the separate Phase 7I settlement. See [Campaign Battles](Campaign_Battles.md) for battle preparation, checkpoints and the result transaction.

## 7I · Salvage

Use official recovery, salvage shares, exchange restrictions and ransom. Retain standard Skill 4 PV-based Salvage Points for official share accounting, independent of pilot skill and equipment EPV. Use EPV resale values for equipment valuation and ransom where applicable. Verify the exact conversion between those accounting bases before implementation. Recover surviving personnel separately. Adopt persistent infantry barracks and emergency deployment. Preserve official recovery and resale restrictions. Flag any salvage/resale arbitrage before changing formulas.

The Alpha Strike sale basis on p. 154 is 20 SP per standard Skill 4 PV. Apply the salvage percentage, or one-quarter for Exchange, to the total eligible standard PV × 20 SP. The implementation truncates the credit to whole SP before conversion to C-Bills. Use EPV resale pricing for acquisition and equipment ransom. See [Campaign Salvage](Campaign_Salvage.md).

## 7J · Military career

Use official rank progression and demotion, parent commands, procurement modifiers, training discounts, assigned missions and fixed military support and command terms. Extend to historically eligible factions. Military funds use C-Bills. Preserve the approved standing thresholds: 0–2 Sergeant/Point Commander, 3–4 Lieutenant/Star Commander, and 5+ Captain/Star Captain, subject to verification against applicable tables before implementation.

Enlistment clears debt through state ownership transfer. New enlistments have a 12-month commitment. Lawful discharge after 12 months grants two unit equivalents. Apply official former-unit repurchase and rogue departure rules.

See [Military Career](Campaign_Military.md) for fixed terms, rank persistence, service eligibility and release to mercenary service.

## 7K · Interface

Use the strategic map as headquarters. The header holds company, treasury, date and menu. Company overview opens from the menu. The right panel shows selected system, owner, services and travel, with expandable planetary details. Bottom navigation provides Units (including Workshop), Personnel, Market, Contracts or Orders, Finances, Factions and Advance Month. Reuse Army Builder, unit cards, painters and the portrait editor. Use Roboto, dark panels, #63593D headers, icon tooltips and scrollable lists. The advance dialog shows projected income, expenses, balance, completed activities and pending battles.

## 7L · Validation

Validate both careers on Windows with seeded 12-, 36- and 120-month runs. Verify the economy, progression, travel, save/resume, career transitions and manual/auto-resolve equivalence. Android remains deferred. Dynamic history, advanced piracy and black-market integration require their separately approved milestones. Keep source PDFs, restricted datasets, derived data and private builds local.

## Phase 7 source review

Use the [calendar source notes](Campaign_Calendar.md#verification) and [shared scale references](Force_Organization.md#source-precedence-and-phase-7). Reconcile military commands, contract negotiation, loss compensation, training and temporary hires at their implementation gates. Resolve contract-roster amendments, temporary-hire prices, exact salvage exchange and purchased-support accounting before enabling those operations.

## Phase 8 · Dynamic universe

[Strategic Simulation](Strategic_Simulation.md) records the approved 8A–8H design and execution checklist. Its faction and system PV economy is independent of the company's C-Bill accounts, tactical rosters and agreed campaign rules.
