# Combat AI

Phase 4F adds independent difficulty presets, visual AI versus AI and seeded batch runs. See [AI automation](AI_Automation.md) for battle controls, profiling and output formats.

Enemy combat is automatic by default in Army Builder battles. Menu → Enemy combat changes those battles to manual independently of Enemy movement. The two AI combat scenarios use automatic Enemy declarations and manual Movement for repeatable setups. They disable Forced Withdrawal and Morale so the damaged test unit can hold. The existing rule and Phase 4A scenario controls remain available.

## Decision and execution

`CombatUtilityAi` uses deployment order among units eligible under `BattleTurn.IsCombatAttacker`. It previews visible unit targets and fitted firing modes with the same APIs used by the player. Firing arcs, range, LOS, movement, cover, ability eligibility, and weapon and ammunition modifiers are resolved by the existing simulation. The chosen order uses normal melee, weapon or skip commands. One declaration is processed per update. Existing physical declarations already committed during Movement are respected. Combat rolls still occur at side handoff and damage remains deferred to End. Enemy-owned optional attack reactions pass by default. Allied reaction prompts and mandatory support choices retain manual control.

Damage distributions reuse the existing weapon odds calculation, including correlated Dual-Factor dice and point designations. Physical attacks keep one 2D6 roll and their normal minimal-damage gate. Friendly declarations already targeting a unit are combined as probability distributions. The scorer considers the expected additional damage before depletion, the increase in chance of depleting the target's remaining armor and structure, and damage that would exceed that total. Previously assigned damage is an expectation, and the policy never reads rolled values or applies damage. A visibility predicate can restrict candidate units when a visibility system is enabled.

## Prototype weights

Weights live in `Assets/Battlefield/Presentation/Resources/CombatAi.json`. The Phase 4A movement weights are unchanged. The existing personality menu and pilot GUID overrides apply to both policies.

| Term | Weight | Interpretation |
|---|---:|---|
| Hit | +0.28 | Hit probability scaled by useful damage up to one point |
| Damage | +1.20 | Expected new damage up to remaining armor and structure |
| Destruction | +2.80 | Marginal damage-based destruction probability |
| Critical | +0.55 | Nonlethal armor penetration, natural 12 and select intrinsic trigger potential |
| Threat | +0.80 | Useful damage and destruction weighted by target weapons, size, artillery and attack availability |
| Role | +0.24 | Small range or mode affinity derived from the existing role classifier |
| Excess | −0.25 | Expected damage that cannot be used after assigned fire |
| Self-damage | −1.25 | Expected physical self-damage |
| Pass threshold | 0.11 | Pass unless the best supported action exceeds this utility |

Aggressive scales destruction and threat ×1.25 and hit reliability, excess and self-damage ×0.70. Defensive uses ×0.85 and ×1.30. Balanced uses the table directly. Equal scores keep stable roster and firing-mode order. Diagnostics record score components, predicted damage and the best alternative targets without affecting selection.

Destruction scoring forecasts armor and structure depletion before critical effects, optional reactions and later board changes. Critical potential is a heuristic, including a bounded natural-12 contribution. The histogram caps at 128 points for unusually durable mod profiles. The policy evaluates unit attacks with normal automatic roll designations. Opportunistic Charge/DFA declarations, artillery, BSP, building attacks, heat-only and control shots, Swarm retarget strategy, optional reaction spending and coordinated or linked attacks remain outside this policy. MAR still resolves targets with its normal point rolls. AI allocation across multiple separate attackers uses the probability of committed friendly orders. Manual split-fire and all other existing commands remain available.

## Phase 4C heat and risk

Each legal weapon profile evaluates OV zero through the cap returned by `BattleTurn.MaxOverheat` and uses the same previews as the human player. Existing useful damage and marginal destruction terms price the extra damage once. Melee and pass share the no-weapon cooling forecast. A weapon declaration subtracts the expected future penalty above that cooling baseline. Equal scores keep the earlier mode, target and lower OV ordering. The selected OV commits through the regular attack command and adds heat even on a miss.

The forecast and actual End step share the heat calculation. It accounts for current heat, engine hits, water, temperature, known fire/magma exposure, the two-point external cap and shutdown/restart. Future accuracy, ground MV and TMM come from the unit's authoritative stat modifiers. The policy estimates plausible HT using the existing damage and heat distribution, including MAR designations and Dual-Factor’s shared die. It samples the nearest three visible direct-fire threats and uses their current positions and facings as a next-turn exposure proxy. It does not read resolved dice. Changes in opposing positions, optional heat ammunition choices and newly received engine criticals are outside the forecast.

Defaults live in `Resources/HeatRiskAi.json`. Each added weapon TN costs 0.62, relative ground MV lost up to 1.10 and each lost ground TMM 0.72. Losing an affordable nearby ground exit costs 0.75. A nearby valid jump landing reduces the ground mobility and ground TMM terms to 35%. Shutdown replaces those separate penalties with 6.0. Ground exits use terrain costs, clearance and occupancy for ordinary adjacent movement. Actual movement still uses the full planner, including bridges, rooftops and withdrawal routes.

The future cost scales with expected direct damage relative to remaining armor plus structure, capped at a ratio of 1.5 and weighted by 0.85. It also scales by personality (Aggressive 0.58, Balanced 1, Defensive 1.45), role (Brawler 0.86, Support and Transport 1.12, others 1), and forced withdrawal (1.25). Heat risk changes the cost of a future impaired activation. It adds no separate damage or destruction reward. Phase 4A and 4B weights remain in their existing settings. Enemy deliberate overheating in End remains a manual option for special circumstances.

Decision diagnostics show the initial stage, no-weapon cooling, risk context, OV forecasts, shutdown probability and rejected attack scores. Use **AI heat · Cooling and withdrawal** to compare a warm jumper in water, a crippled retreating unit, a unit restarting from shutdown and an eligible opposing HT shooter. **AI heat · Finishing and risk** uses manual Movement and exposes a damaged target that can be finished with OV. Repeat the latter under Aggressive, Balanced and Defensive with the same resolution method and actions. Enemy AI can finish a side without further input. Normal phase and reaction controls remain available.

## Checks

- In Menu → Scenarios → AI combat · Target priority, hold both sides during movement. Pass Allied combat and open the detailed log. Inspect the damaged tank and intact target, and compare the first and later enemy declarations.
- Use AI combat · Mixed and melee to compare vehicle, BattleMech, airborne, infantry and battle armor interactions around LOS obstacles and close contact. Move the Allied hover vehicle away to change available physical targets.
- Cycle the next battle's resolution method and restart either fixture. Inspect Standard, MAR and Dual-Factor logs.
- Start an Army Builder battle. Toggle Enemy combat to Manual and verify the usual enemy controls return. Enemy movement has its own toggle.

## Phase 4D combined arms

The movement and combat policies share `Resources/CombinedArmsAi.json`. Ground and jump approaches compare contact damage with normal positioning and account for expected self-damage, remaining durability and personality. Charge and DFA use the normal approach reservation, movement budget and final facing. They commit during Movement and resolve in the existing combat batch. Movement also values probe contact, TAG positions, ECM/ECCM coverage and viable passenger drop positions.

On the AI Combat side, spotters prioritize legal arrival-turn TAG/LTAG opportunities and support ready IF or semi-guided shooters. Ordinary IF still uses the existing spotter ranking and reserves its chosen spotter on declaration. Eligible Narc shots weigh future missile support. The artillery policy compares Standard and fitted alternate rounds, including homing. It estimates area effects from all 2D6 totals and scatter directions, using the authoritative vertical blast distance. It penalizes friendly collateral, discounts delayed hits and conserves ammunition. Homing estimates designation opportunity at launch and uses successful TAG results on arrival. TAG, Narc and artillery retain their supplemental declaration timing.

Weapon scoring includes heat-only shots, competing FLK/HT designations, Magnetic Pulse and Swarm/Swarm-I. Swarm odds reuse the preview calculation, including the shared Dual-Factor pilot die. Infantry and transport decisions use carrier speed, reach, bay capacity and safe dismount opportunities. Movement uses the existing transport and physical commands. The AI selects ECM, ECCM, Split and active STL in End based on nearby threats and jammed links. Allied End options still wait for input.

| Scoring term | Default |
| --- | ---: |
| Enemy heat / disruption | 0.55 / 0.50 |
| Friendly collateral | 3.00 per expected point before personality |
| Artillery reserve | 0.50 divided by the square root of available launches |
| Physical self-damage / approach margin | 1.50 / 0.35 before personality and durability |
| Electronics / transport | 0.30 / 0.55 |
| Supplemental threshold | 0.22 |

Artillery uses up to eight occupied aim points and forecasts the current board. TAG considers up to eight targets and four shooter previews per target. The movement policy scores up to 12 legal contact approaches per mode. AI decisions log scores, the best supplemental alternative, legal physical approach counts, transport choices and electronic state changes. Exposure, future homing readiness and transport delivery are heuristic estimates.

Use **Menu → Scenarios → AI combat · Combined arms** for artillery, TAG/LTAG, IF and ECM positioning. Use **AI movement · Airlift and bridges** for internal VTOL transport, BA deployment and ground approaches across the river. Turn on **AI decisions** and **Detailed combat log**. Independent Enemy movement and Enemy combat settings still govern Army Builder opponents. See [Action Audit](Action_Audit.md#phase-4d-ai-coverage) for sources and manual actions.

## Phase 4E.2 objective coordination

The mission coordinator reads each side's visible goals, the public battlefield, current units and friendly reserve entry edges. It allocates jobs from mission VP, deadlines, remaining requirements, distance and unit capabilities. Pilot aggression, defensive preference and optional group roles affect fit. Groups bias shared assignments and spacing. They do not change the initiative or activation rules. The roster's stable order breaks ties.

Movement uses the existing legal plans. Objective progress, preservation, assigned hexes and entrance lanes compete with cover, heat, route hazards and expected fire. Repeated attempts that make no progress can use a detour hint from the established long Ground route search. Previous positions score lower to discourage oscillation. The existing planner still checks the actual path, elevation, clearance, occupancy and remaining MV. A movement selection can finish with a legal extraction, cargo load or unload, or asset-capture action. Units with an ongoing scan or cargo get continuity in their job assignment. Unassigned units screen specialists or hold a reserve position.

Combat looks for authorized scans first. Multiple scanners use distinct targets. The normal weapon policy adds value to threats near objectives, cargo and escorts while retaining the expected-damage limit for attacks already queued. Known target structures use the same weapon and physical previews as manual play. Artillery candidates include expected collateral on publicly known defended structures. Existing electronics, TAG and other support logic stays in use. No decision uses future rolls or an unrevealed facility identity. Assignment invalidation follows phase, round, roster changes and mission events.

Mission scenario fixtures still begin in Manual. The menu command **Mission AI** cycles Manual, Enemy and Allied for the current fixture. Army Builder continues using its independent enemy movement and combat controls. Either side can be the attacker. The **AI decisions** option records objective ID, duty, tactical role, group role when present, point, priority, suitability and timing.

Scoring defaults live in `Resources/MissionAi.json`. Progress uses 1.35 per improved hex, reaching an anchor adds 2.4, and executing a legal mission action adds 12 plus task priority. Independent terms scale preservation, objective-target fire, congestion, urgency, backtracking and group fit. Site and target searches admit up to six candidates per goal by default. The coordinator estimates future reach from current movement and uses the existing route planner when executing orders.

The policy plans the current activation plus short-range positioning. It does not forecast opposing future orders, reserve a full multi-turn corridor or coordinate a dedicated support purchase and reaction strategy.
