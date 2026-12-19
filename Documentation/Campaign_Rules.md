# Campaign Rules — Approved Draconis Reach Revision

Status: approved design, not implementation. Supersedes conflicting earlier campaign design; preserve unrelated decisions. Draconis Reach is primary campaign reference; AS:CE and errata govern tactical rules. Older sources fill gaps only. Custom overrides below take precedence.

## Scale and deployment

Phase 8 review must reconcile the campaign overrides below with the [Phase 3G Army Builder presets and Draconis Reach errata](Force_Organization.md#source-precedence-and-phase-8).
- Scales 1/2/3: 110/220/330 Combat PV; 4/8/12 slots; existing map sizes. Infantry and battle armor use half a slot; other units one. Unlimited ownership and contract reserves; limits apply only to deployment. Voluntary scale progression; retain skill-adjusted Combat PV.
- No free BSP or unused-PV conversion. Purchase support per battle with SP; mission-provided support possible. Provisional 25 SP/BSP, cap 10 BSP per scale per battle; unused purchased support expires after battle.

## Economy
- Machine EPV = official Skill 7 PV. Pilot EPV by skill 0–7: 30,24,18,12,6,4,2,0. Purchase/recruit EPV × 50 SP; normal sale EPV × 25; monthly maintenance EPV × 6 for all owned machines and permanent personnel, including reserves. Preserve separate pilot/machine ownership.
- Base pay 500 SP × contract scale × negotiated percentage. Preserve historical markets, refitting and existing repair cost system.
- Battlefield salvage follows Draconis Reach mechanics using standard Skill 4 PV-based Salvage Points, independent of pilot and EPV. Defer exact SP conversion. Apply entitlement, retention and exchange in the official accounting. Adopt equipment buyback/ransom, official recovery and surviving personnel reclamation. Normal resale requires repair; flag potential resale arbitrage without changing formulas.
- Adopt official support rights: Straight covers stated repair/heal/rearm percentage; Battle covers 100% repairs plus stated permanent loss percentage of machine base EPV purchase price. Only contract-incurred damage/loss eligible. Adopt transportation reimbursement rules.
- Adopt official repair downtime, healing and rearming. Armor-only and eligible non-crippling Omni repairs avoid next-track downtime; other repaired units miss next track in same month. Pilot healing one wound between tracks, maximum two per month.
- Hiring halls: 80% maintenance discount outside contracts for up to six months, reset after three consecutive months of normal maintenance. Official service discounts. Temporary hires for all supported unit types, EPV-based per-battle pricing deferred; normal deployment limits apply.

## Contracts and command
- Adopt revised negotiation tables, employer modifiers and procedural contract generation integrated with dynamic strategic universe. General Reputation supplies steps, capped at twice contract scale; maximum increase per term = scale steps; maximum two exchanges of two steps for one; reputation not consumed. Do not combine reputation scores.
- Adopt eleven revised tracks: Assault, Breakthrough, Defend, Flank, Meeting Engagement, Objective Raid, Pursuit, Pushback, Recon, Retreat, Strike; official objectives, combat pay, complications and victory conditions adapted to procedural maps.
- Integrated: assigned mission/deployment, frequent additional orders. House: assigned mission/deployment, moderate additional orders. Liaison: limited mission/deployment choices, occasional additional orders. Independent: all legal choices, no command-imposed additional orders. Scenario restrictions take precedence. All levels retain player unit selection and full tactical control. Adopt contract-specific Command Complications. No custom refusal/postponement; official withdrawal, debt skipping and termination apply.

## Reputation
- Separate General (professional credibility, negotiation, prestige, temporary hires, financial reliability) and Faction (political relationships, market access, discounts, contract eligibility, military promotions). Both influence loan eligibility. Persistent, uncapped, no passive decay or allied propagation. Start General +1, affiliated faction +1, others 0.
- Successful contract: General +1, employer +1, enemy -1. Ordinary defeat, draw and individual battle results: no change. Emergency termination: General/employer -1; breach: −3 General and −3 employer reputation; excessive unauthorized destruction: General/employer -1; prolonged debt: General -1 per six months.
- Faction thresholds: <= -10 no purchases/contracts; -9 to -5 +50% basic; -4 to -1 +25% restricted; 0 normal; 1–4 -5% standard; 5–9 -10% advanced; >=10 -15% full historical availability. Preserve unrestricted strategic travel and existing other market rules.

## Military careers
- Adopt Draconis Reach regular military economics, support, command and promotion/demotion rules. Own faction reputation determines rank: 0–2 Sergeant/Point Commander; 3–4 Lieutenant/Star Commander; 5+ Captain/Star Captain. Higher ranks unlock rarer historically available equipment, greater mission selection, independence and salvage privileges. Preserve parent-command benefits and faction/year restrictions.

## Personnel
- All permanent pilots named, unlimited. Adopt official named-pilot progression thresholds, combat-pay allocations and MVP bonuses. Authoritative progression tables and applicable errata take precedence over contradictory examples. Allow paid training outside combat. Retain skill-adjusted Combat PV and pilot EPV; exclude handicap. Edge and Edge abilities configurable; SPAs trainable. Adopt SCA training escalating costs, one active SCA per battle and official initiative compensation. Exclude formation training and bonuses.

## Recovery and piracy
- Adopt Warchest Debt for maintenance/transport, mandatory repayment of at least half incoming SP, six-month rules, official track skipping once per debt episode and temporary command downgrade. Keep voluntary loans separate from Warchest Debt. Mandatory debt repayment takes priority, and debt cannot finance loan repayments. Emergency termination below two-thirds of contract scale Combat PV, counting all surviving eligible company units including reserves. Adopt official voluntary battlefield withdrawal. Allow piracy with General/Faction Reputation consequences and black-market integration.

## Implementation notes
- Phase 1 complete, commit 7ae590f; 29 Edit Mode and 9 Play Mode tests passed, zero build warnings/errors as reported.
- Verify official details locally before implementation. Flag contradictions (including potential salvage resale arbitrage). Do not silently resolve unapproved questions. Defer temporary-hire prices, BSP balancing, command-order frequencies and other unresolved numerical parameters. Preserve existing architecture, strategic map, dynamic universe and unrelated approved designs. No campaign implementation before its roadmap phase.
