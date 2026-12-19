# Phase 4B combat AI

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

Destruction scoring forecasts armor and structure depletion before critical effects, optional reactions and later board changes. Critical potential is a heuristic, including a bounded natural-12 contribution. The histogram caps at 128 points for unusually durable mod profiles. The policy evaluates unit attacks with normal automatic roll designations. Deliberate OV and heat strategy, opportunistic Charge/DFA declarations, artillery, BSP, building attacks, heat-only and control shots, Swarm retarget strategy, optional reaction spending and coordinated or linked attacks remain outside this policy. MAR still resolves targets with its normal point rolls. AI allocation across multiple separate attackers uses the probability of committed friendly orders. Manual split-fire and all other existing commands remain available.

## Checks

- In Menu → Scenarios → AI combat · Target priority, hold both sides during movement. Pass Allied combat and open the detailed log. Inspect the damaged tank and intact target, and compare the first and later enemy declarations.
- Use AI combat · Mixed and melee to compare vehicle, BattleMech, airborne, infantry and battle armor interactions around LOS obstacles and close contact. Move the Allied hover vehicle away to change available physical targets.
- Cycle the next battle's resolution method and restart either fixture. Inspect Standard, MAR and Dual-Factor logs.
- Start an Army Builder battle. Toggle Enemy combat to Manual and verify the usual enemy controls return. Enemy movement has its own toggle.
