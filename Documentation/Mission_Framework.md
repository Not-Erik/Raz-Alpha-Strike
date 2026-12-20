# Phase 4E.1 mission framework

Choose a mission and the attacking side above the Unit Browser in Army Builder. In the role picker, open Mission parameters to set turn limit, layout seed and objective VP. The Scenarios menu has a playable fixture for each archetype and variant. Click the objective summary for the local player's objective list, status, VP and known site coordinates. Units, attacks and commands still use the normal battlefield.

## Local rules and digital adaptations

*Hot Spots: Draconis Reach* pp. 167–175 governs tactical tracks, command loss, scans and component recovery. *Hinterlands*, its local v2.41 errata and the existing Supplemental precedence apply where the newer tracks leave gaps. AS:CE pp. 29, 38–42, 48–53, 68 and 76–79, local v7.02 errata and replacement tables continue to govern turn timing, movement, combat, damage and electronics. The layouts, buildings and placeholder units are original. Published maps, artwork and narration are outside the project.

| Archetype | Limit | Main objectives and deployment |
| --- | ---: | --- |
| Assault | 8 | Attacker sustains contact, defender stays in the field. Both can win the attrition race and clear the field. |
| Breakthrough | 8 | Attacker crosses and exits the opposing edge. Defender engages and disables the breakthrough force. |
| Defend | 6 at Scale 1, 8 at Scales 2–3 | Central line and commander objectives. A defending reserve can enter at the end of turn-one Movement. |
| Flank | 8 | Reinforcements from a flank on turn two, outposts, cut-off zone and defensive fallback. |
| Meeting Engagement | 6 | Both sides enter on turn one. Engagement, attrition race and structure damage. |
| Objective Raid | 10 | Indestructible cargo sites, recovery and extraction. Defender guards the sites and scores per disabled raider. |
| Pursuit | 10 | Both start from the same edge, pursuers on turn two. Escape, interception and force speed restrictions. |
| Pushback | 8 | Two attacking entry groups, pressure and damage objectives. Defenders score extraction only on turns 6–8. |
| Recon | 8 | Scan, observe and extract from turn five. Defender scores survival and denial. |
| Retreat | 10 | Same-edge staggered entry. Identify, escape or outrun the pursuers. |
| Strike | 8 | Scan neutral-looking facilities, reveal the command site, destroy or protect it. |
| Variants | 8 by default | Escort, convoy interception, asset capture, facility protection, assassination, individual duel and team duel. |

The existing Scale 1/2/3 Track PV, capacities and BSP formula remain in Army Builder. The Pushback fixture supplies an explicit second attacking force. It uses placeholder units and grants no general Army Builder budget exemption. Individual and team duels validate roster sizes and exclude BSP. Standard mission deployment patterns specify an edge, an inset and entry timing. Held Defend units enter at standstill during the Movement-to-Combat transition. A blocked entry retries on later turns. Commanders remain fixed and take the track's −2 initiative penalty when destroyed. An owner-assigned commander takes priority; automatic selection uses the best skill with deployment order breaking ties.

Scans start in Combat and finish at the next End. The scanner can make a weapon attack on its first turn, with physical attacks barred for that turn. On the second turn, physical attacks are available and weapon attacks require an eligible working probe on the target. Standard scans require LOS within two hexes. PRB and WAT reach three; light probes reach four with LOS per the equipment row; BH reaches six. The adapter rounds odd scan distances down to complete two-inch hexes and uses existing ECM coverage checks. Infantry and BA scan facility interiors from the site. No fog-of-war system is added. Hidden facility identity is kept out of the attacker's HUD until a scan reveals it.

Lock a path waypoint on a permitted edge and use Extract with at least 2″ unspent. This spends the activation and records a separate extraction result, including carried units and components. Use Load or Unload for cargo on a legal stationary or planned destination. Conventional infantry and BA can help load a carrier; they cannot carry components themselves. Component capacity uses SZ or floor(CT/3), with a 2″ ground-MV penalty while carrying cargo. Destroyed carriers leave recoverable cargo. The capture variant allows dismounted infantry/BA to capture a crippled adjacent enemy on a compatible elevation. This is a digital scenario rule.

## Progress and results

The framework evaluates both sides together after the End steps and tracks first-to-threshold ties by objective. Objective specifications accept VP, deadlines, repeatable awards, dependencies, starting or surviving population and PV measures, and unit-type filters. Starting populations include turn-one entrants and exclude later reinforcements. All PV calculations use skill-adjusted combat values. A normal mission win requires earning more VP and completing an objective. Eliminating one side does not stop the other from completing the remaining objectives. Duels have an exclusive surviving-side result, with simultaneous defeat a draw. Results distinguish destruction, prior crippling, forced and voluntary withdrawal, extraction, capture and potential battlefield salvage. Campaign entitlement and economy remain future integration.

Existing AI and manual settings still apply. The [Phase 4E.2 objective coordinator](Combat_AI.md#phase-4e2-objective-coordination) uses the same mission actions. Mission fixtures start in Manual and can assign AI control to either side. The procedural boards use fixed edge patterns and terrain clearances rather than published setup geometry. Detailed scenario force rosters, actual BSP-unit deployments, Pursuit's temporary critical-hit authoring, campaign salvage allocation, and the tabletop jump-with-cargo Piloting Skill Roll are outside this module.

## Phase 5C map integration

Choose one of 18 missions or Random mission in Army Builder. Mission roles selects the attacking side or randomizes it. Open the briefing there, or Start battle to review the selected map and confirm deployment. Draft counts, capacity, budget and historical restrictions are still governed by the shared Army Builder rules. Each side's existing generator suggests Raider, Standard or Garrison according to its role. Saved drafts, unit locks, custom purpose settings and normal army editing still apply.

Generated and edited maps share deterministic objective placement and the same deployment forecasts. A preferred site moves to a nearby eligible site if it conflicts with water, a bridge or an authored object. The map file keeps its own terrain and structures. Garrison deployment for Objective Raid and Strike favors the objective area. Each deployment wave uses legal ground spaces without assuming the enemy has vacated them in the live game. The preview shows force entrances, actual planned slots, extraction edges and public sites. Hidden Strike information stays concealed until discovered or until the final results.

The unopposed route forecast uses movement permissions, terrain budgets, deployment turns, objective deadlines, consecutive turns and the 2-inch exit requirement. Cargo includes the return leg at reduced ground MV. Infantry can load a compatible carrier. The briefing warns about insufficient potential progress. It estimates movement before enemy actions and can miss useful combinations of movement modes. Retain a reachable alternate objective when fielding a specialized force.

Draconis Reach pp. 171–175 provides the deployment, site and force-role references. Pursuit and Retreat preserve the same entry edge and turns 1/2. The pursuers are the opening force and count in starting-force objectives. A true later reinforcement remains outside starting totals. Pursuit Prevention uses all extracted starting PV. The defender's higher extraction objective still applies its movement eligibility. Retreat AI can assign units to the turn-four fallback, lead a visible fleeing scan target and lower fire priority against a target still being scanned. VP overrides, track limits and the approved mission termination rules are unchanged. The printed Pursuit Escape award on p. 172 is 300 VP. The existing digital template retains 200 VP pending a ruling. Campaign salvage entitlement remains deferred.

At battle end the scrollable results show both sides' objective progress and VP, casualties, withdrawals, extracted units and cargo, and potential salvage candidates. Run the seeded balance matrix with the shipping player's -batchmode -nographics -alphastrike-mission-balance argument, an output CSV path and -alphastrike-seed 5100. The matrix crosses each template with all three scales, three terrain settings and swapped attacker sides. It records the same game results and AI timings as the existing headless batch driver, with separate setup and per-objective CSVs.
