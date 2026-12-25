# Phase 8 strategic simulation

This is the authoritative Phase 8 design under [Campaign Rules](Campaign_Rules.md). Approved project adaptations take precedence over reference material. The simulation runs monthly, deterministically, using abstract military PV. Historical events set diplomatic and political circumstances while military outcomes can diverge. Reuse the campaign transaction, astronomical route graph, atlas and existing Draconis Reach missions. Tactical rules, older saves and assets retain their existing behavior. Individual formations, ships, convoys, fuel, tactical mission types and Android are outside this phase.

## 8A · Historical data and calibration

Audit the private Phase 7 import and local MekHQ 0.51.0 installation for population, USILR, industry, technology, output, resources, capitals, ownership, deployments and garrisons. Review newer RandomGarrisonTable and PlanetaryGarrisonGenerator where unavailable locally. Consult Hot Spots, Interstellar Operations: BattleForce, historical deployment tables and Xotl's RAT military-strength compilations. Keep documented, inferred, generated and missing data distinguishable. Never turn estimates into canonical records. Prioritize available playable starts through 3061 and preserve later historical browsing and campaign start locks.

One lance equals one Scale and 100 PV. A company is 300 PV, battalion 900, regiment 2,700 and three-regiment brigade 8,100. Convert documented Clan formations into equivalent scales. Individual MekBay prices do not enter the calculation. Compute reference regular strength from dated historical formations and subtract regular PV already committed to garrisons, operations and wars before opening reserves. Local militia is separate. Include documented off-map Clan homeworld resources and forces where justified, and label configurable fallback values.

| Tier | Garrison classification | Normal PV | Economy gross PV/month | Economy net PV/month |
| --- | --- | ---: | ---: | ---: |
| 0 | Uninhabited or undefended | 0 | 0 | 0 |
| 1 | Small Periphery world | 300 | 2 | 1 |
| 2 | Ordinary world | 600 | 4 | 2 |
| 3 | Border world | 900 | 10 | 5 |
| 4 | Military or industrial center | 1,800 | 20 | 10 |
| 5 | Regional capital | 2,700 | 40 | 20 |
| 6 | National capital | 8,100 | 80 | 40 |

Garrison and economic tiers are independent. Use documented classifications first, then conservative historical, economic and geographic inference. Document thresholds, coverage, reference strength, garrison and economic distributions and uncertainty.

## 8B · Military economy

Track faction free regular reserve, committed PV, garrison PV, gross/net production, War Pools and transit. Track system ownership, military state, normal/current garrison, economic tier and production contribution. Weight known economic evidence by industry 35%, output 30%, technology 20%, raw materials 10% and agriculture 5%. Missing inputs do not count as zero. Use a bounded logarithmic population modifier where reliable. Abstract maintenance consumes half the gross table. Calibrate with evidence toward approximately 10–15% annual regular replacement for major factions without imposing uniform rates. Reserves have no arbitrary cap or decay.

Draw on net production before existing reserves. Reinforcement priority is threatened capitals, threatened major strategic/industrial systems, active War Pools and offensives, other threatened garrisons, Border Disputes, depleted garrisons, then general reserve accumulation. Skip peaceful, full and uncommitted garrison updates. A mobilized force remains a commitment until returned, lost or reassigned. Transfers conserve PV.

## 8C · Logistics

National capitals, regional capitals and major industrial centers are primary, regional and industrial hubs respectively. Explicit hub records and overrides take precedence on inhabited worlds, including a designation of None. Dated capitals and the existing dual grade-A industry/output rule are retained. The atlas and campaign record the origin of each designation.

Coverage hubs are gameplay inferences. For each faction with at least three inhabited, singly owned worlds, aim for one hub per twelve worlds rounded up, with a minimum of two for eight or more worlds. Existing sites count toward the target and remain in place even when they exceed it. Candidates need at least two friendly neighbors, directly or through one connector, plus industry grade C or better or a dated population of at least 100 million (10 million for factions below 100 worlds). Favor underserved systems within 60 LY, stronger industry and output, population and connectivity. Keep new sites at least 45 LY from another hub. Break ties by stable system ID. Inferred sites with grade B industry and grade C output or better are industrial, with other additions classified as regional.

Reevaluate the affected factions after transfers using current ownership and dated evidence. Older strategic saves reclassify once on history binding without changing PV, income or ownership. Dispatch monthly from the eligible friendly hub with the fastest valid astronomical route. Reuse the original-coordinate 30-LY graph and existing campaign travel-time calculation. Deduct at dispatch, persist transit and credit only on arrival. Controlled and otherwise permitted friendly nodes and connectors can route traffic. The contested endpoint is allowed. Enemy intermediate systems cannot serve as unrestricted routes.

Revalidate after ownership changes. Cancel isolated shipments, return the PV to its source account once, indicate Supply Cut, and block new shipments while isolated. Attrition proceeds. Ordinary reinforcement is initially capped at 25% of garrison capacity per month. Disputes and war offensives have separate limits. Hubs do not carry individual inventories.

## 8D · Diplomacy and invasions

Relationships are Allied, Neutral, Border Dispute and War. Only eligible hostile relationships produce dynamic local disputes. Formal wars, civil wars, alliances and treaties are scripted.

A dispute can take one directly reachable enemy system. An origin must be neither threatened, depleted nor otherwise committed. Leave at least 15% of normal garrison capacity at home and mobilize at most 85% from actual local PV. An initial-only reserve supplement can add up to 75% of the mobilized amount. Replenish the deployed force only below its sustainable ceiling of 85% of normal source capacity. The same PV cannot replenish the source and the deployment. Select targets using industry, value, feasibility, strategic significance, supported claims, distance and bounded randomness. Roll seeded 1D1000 per eligible source monthly. Critical reserves disable disputes. Low, normal, high and very high bands use 5, 10, 20 and 30 favorable faces. Base bands on documented/reference strength, production, commitments and threats. There is no arbitrary overall conflict cap.

On each scripted war declaration, each participant contributes 50% of its then-free reserves to an independent War Pool. War offensives use that pool and can proceed independently. Reinforce viable fronts before opening others. Return uncommitted and surviving forces to their correct accounts. Scripted peace ends hostilities and does not restore historical borders. Failed invasions may restart during active wars.

After arrivals and commitment validation resolve each active invasion once monthly. Each side rolls independent 2D6. The stronger/weaker modifier is 0/0 through 1.10×, +1/−1 above 1.10× through 1.25×, +2/−2 above 1.25× and below 1.50×, +3/−3 from 1.50× and below 2.00×, and +4/−4 from 2.00×.

| Modified roll | Target PV damage | Minimum PV |
| --- | ---: | ---: |
| ≤3 | 2% | 25 |
| 4–5 | 4% | 50 |
| 6–8 | 8% | 75 |
| 9–10 | 12% | 100 |
| 11–12 | 16% | 150 |
| ≥13 | 20% | 200 |

Use the greater of percentage or minimum and cap by both combatants' starting PV. Apply damage simultaneously. Adjust conquest progress by twice the difference between the defender and attacker proportional losses, clamping monthly change to ±25 percentage points and total to 0–100. Attackers must survive to conquer at 100% or after destroying the defenders. Mutual elimination never grants conquest. Abandon after three consecutive months at zero without advance. On capture fill the new garrison from the survivors up to capacity and return the excess to the proper origin/pool. Defenders do not transfer automatically. Recompute economy, ownership and logistics. Recovery is 25%, 50%, 75%, 100% over four months. Restore garrisons through ordinary reinforcement.

## 8E · Historical events and civil wars

Allow editable, date-based scripts referencing existing factions. Prioritize the Fourth Succession War, War of 3039, Federated Commonwealth formation, Free Rasalhague Republic, Clan Invasion, Tukayyid, and FedCom Civil War where supported. Use authoritative sources for dates, participants and targets. Clan factions and invasion regions follow historical context. Tukayyid may adapt to an eligible system if the original target is invalid. Jihad and Blackout remain outside active scope. Keep starts within an ongoing conflict valid.

Skip or adapt invalid targets and participants against current facts. Do not resurrect eliminated factions without historical basis, overwrite unrelated ownership or reset forces. Civil wars activate only historical separatists. Use documented allegiance and current ownership for partition. Militia follows its system. Separatists receive 40% + 1D20 of available regular reserves, rolled once, with documented overrides allowed. Transfer existing commitments and transit exactly once according to allegiance. Hubs and production follow ownership. Reuse war, peace and invasions.

## 8F · Campaign integration

Offer existing Draconis Reach templates and variants near active conflicts through the existing eligibility, employer, reputation, reward, deadline and objective logic. Use existing settlement for manual and headless battles. An attacker victory contributes +1, a defender victory −1 and a draw zero to the monthly invasion roll from the attacker perspective. Aggregate and clamp to ±1 per invasion/month by default. Account for actual permanent losses once. Do not charge player equipment twice or duplicate strategic losses, and preserve the militia/regular distinction. Tactical rule and mission behavior remain unchanged.

## 8G · Interface

Extend the existing HQ and optimized 10-LY map. Filled circles indicate hubs, hollow circles inhabited non-hubs, black circles uninhabited systems, and distinct rings contested systems. Animate faction-colored invasion arrows from strategic origins, with wars starting at relevant frontier staging systems independently of supply hubs. Keep political fills legible.

System/invasion details include current PV, conquest progress and duration, monthly rolls and modifiers, transit and arrival dates, supply, economy/garrison tiers and hub/production. Add Political, Military, Economy, Logistics, Diplomacy and Historical Claims filters. Claims must have real evidence. Add compact/detailed news for war, peace, partitions, captures, battles, recovery, arrivals and supply cuts, and faction summaries for reserves, garrisons, commitments, pools, production and transit. Add Database Editor controls for classifications, hubs, production and supported events. Batch and cull overlays, cache static data, update on changes and avoid per-system objects, per-system Update methods and unnecessary atlas rebuilds.

## 8H · Validation and tuning

Run seeded campaigns for 10, 25 and 50 years across multiple starts and seeds. Measure PV conservation, production/replacement, reserves, dispute rates, invasion duration/success, historical outcomes, territorial changes, survival, civil partition, routing and supply, player contributions, monthly CPU cost and atlas responsiveness. Aim for stable peacetime borders and typical invasions of roughly 4–8 months. Tune configurable starting values only against evidence, recording baseline and comparison. Record numerical rounding and other minor adaptations.

Cover RNG/save replay, older save migration, exactly-once monthly and tactical settlement, PV conservation, simultaneous damage/minimums/boundaries/mutual elimination, dispute caps, pool isolation/peace, delayed arrival/invalidation/refund/restoration, historical divergence/mid-era starts, and existing manual/headless mission compatibility. Run full regressions and a Windows x64 Pipeline build, validate startup, update the shortcut and capture actual rendered 1080p interface evidence. Hidden or black captures do not qualify. Reports go in `D:/UnityDev/Reports`. Keep restricted datasets, PDFs, source archives and private assets outside Git. Each validated stage gets a local commit. No public push.

## Execution checklist

- [x] Record the approved design and roadmap.
- [x] 8A · Source audit, classification and configurable reference forces. Dated all-faction regular deployments remain incomplete. See the local calibration reports.
- [x] 8B · Versioned economy snapshot, production, reserve accounting and conservation. Allocation services are added by logistics and conflict stages.
- [x] 8C · Astronomical hub routing, arrival, cancellation and supply accounting.
- [x] 8D · Border mobilization, War Pools, simultaneous resolution, capture and peace.
- [x] 8E · Historical scripts, mid-era initialization and civil partition. Coverage and source limits are in the stage report.
- [x] 8F · Existing contracts and exactly-once campaign battle contributions.
- [x] 8G · HQ, map overlays, news, faction overview and editor. Windows visual inspection is part of 8H.
- [x] 8H · Long runs, evidence-based tuning, regressions, Windows build and reports. The 3061 FedCom frontier,
  older event coverage and incomplete deployment records remain documented limitations.

## Recorded implementation decisions

- The historical catalog stays unchanged. The model reads USILR in technology, industry, raw materials, output
  and agriculture order. Dated local overrides have precedence. LCAF and DCMS BattleMech formations provide
  partial checks; most dates lack complete conventional regular formations and commitment counts. Model estimates
  are labeled procedural.
- The opening fallback uses three companies per controlled world. For factions with at least 100 worlds it uses
  seven years of baseline production if that yields a larger reference. Shared historical Clan claims contribute
  proportionally and a one-brigade off-map floor is an explicitly configurable estimate.
- Tested defaults are 0/1/1/2/3 qualifying rolls per d1000 by reserve band, a 12% ordinary garrison replenishment
  cap and war opening allocations of 150% of target garrison PV subject to pool availability. The original
  0/5/10/20/30 and 25% figures above remain the baseline for comparison.
- Scripted Clan expeditions draw from existing War Pools. A connector or unclaimed uninhabited node within 30 LY
  represents a historically staged expedition. It provides no territory or services. Reinforcements still require
  a valid controlled hub route. Scripts skip ineligible targets.
- Tactical tracks affect the next invasion roll. Destroyed infantry and catastrophic opponent losses debit it once.
  Recoverable enemy units and player equipment stay outside that debit.
- Each company save stores a versioned strategic extension. Before the first strategic transaction, a Phase 7 save
  derives its opening snapshot from the campaign ID and month. Political meshes reuse their geometry when
  campaign ownership stays the same.

## Phase 8.1 · Historical audit

- The expanded timeline includes documented Reunification, Amaris and early Succession War fronts, plus later
  accessions, treaties and campaigns. The Third Succession War uses periodic border disputes to represent its
  long period of low-intensity raids. Dates retain source precision where available and are applied at monthly
  resolution. Year-only events use documented calendar boundaries or the first applicable month. Coalition
  entries represent the supported faction fronts. They do not reconstruct individual regiments or impose outcomes.
- Starting ownership still comes from the external atlas. Settlement retains the simulated border. National
  capital classification uses the stable historical system ID where available. Robinson and New Syrtis are
  recognized as regional seats when controlled by the Federated Suns or Federated Commonwealth in the supported
  period. Their modeled garrison sizes still use the approved tier table. Local overrides take precedence.
  Complete regular strength and deployment ledgers remain unavailable. Published formation counts are partial
  checks on the estimated regular reference.
- War fronts can reach enemy destinations through valid connectors or permitted allies for either combatant.
  The 3061 snapshot separates the Lyran and FedCom sovereign regions. Kathil and Fort Loudon therefore use
  cited regular regiments already deployed locally when hostilities break out. They draw one regiment equivalent
  from the matching War Pool, bounded by its available PV. They only activate against the expected surviving
  opposing faction. They cannot replenish unless the ordinary astronomical hub route is legal.
- A threatened garrison in a Border Dispute can replace up to 8% of its capacity per month. Ordinary and war
  garrison reinforcement retain the 12% limit. The narrower cap reduces the repeated replacement of combat
  losses during nearly even disputes. The reserve-band odds, damage, progress, and retreat rules stay the same.
- Existing strategic saves add newly scheduled future events by stable ID and preserve played history and saved
  event definitions. Phase 7 saves still initialize from the starting month. Later campaign start locks, the
  Jihad and the Blackout remain outside the active scope.

Historical references: [Reunification War](https://www.sarna.net/wiki/Operation_UNION_HOLD),
[Amaris Civil War](https://www.sarna.net/wiki/Star_League_Civil_War),
[Succession Wars](https://www.sarna.net/wiki/History_of_the_Succession_Wars),
[FedCom Civil War](https://www.sarna.net/wiki/FedCom_Civil_War),
[Kathil](https://www.sarna.net/wiki/Battle_of_Kathil_(3062)),
[Fourth Davion Guards](https://www.sarna.net/wiki/4th_Davion_Guards),
[Draconis March](https://www.sarna.net/wiki/Draconis_March) and
[Capellan March](https://www.sarna.net/wiki/Capellan_March). The local audit records source discrepancies and
calibration limits.
