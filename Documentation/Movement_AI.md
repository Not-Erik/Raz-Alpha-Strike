# Phase 4A movement AI

Enemy movement is automatic in Army Builder battles by default. Menu → Enemy movement switches those battles between AI and manual control. Menu → Scenarios contains four AI movement fixtures with manual combat. [Phase 4B combat AI](Combat_AI.md) has its own toggle. Existing rule fixtures retain manual control.

## Decision and timing

`MovementUtilityAi` is pure C#. It uses `BattleTurn.CanMove` and roster order to identify the next unit. It opens Ground, Jump, Sprint, Swim and applicable VTOL altitude-only plans through the same roster API as the player. Hold competes against movement and changes of facing. Infantry may evaluate interior entry and exit. Existing map validation determines roof, bridge, swim and flight options, clearance, occupancy and movement costs. Withdrawal routes come from the existing turn controller. The selected route is committed through `MovementPlan.Confirm`; normal terrain hazards, animation, remaining slots and phase progression are unchanged. The AI closes optional unload windows. Boarding, unloading choices and Charge/DFA declarations are outside this movement policy.

The scorer projects position, stance, depth, altitude and facing for previews. It compares the best outgoing direct-fire expected damage with summed incoming direct-fire exposure, using the current attack method. Existing combat previews supply LOS, arc, range, terrain, cover and legal damage. TMM comes from the shared combat calculation. The score also considers relative elevation, proximity to the role's preferred range, path cost and visible hazards. It never rolls dice or reads concealed mine placements. The current battlefield has full unit visibility. A visibility predicate lets callers restrict the opponent list for future visibility modes.

| Term | Default weight | Meaning |
|---|---:|---|
| Outgoing damage | 2.80 | Best expected direct-fire damage |
| Incoming damage | −1.90 | Sum of expected damage from evaluated opponents |
| Range | −0.48 | Per hex from role's desired distance to nearest visible opponent |
| Mobility | 0.32 | Authoritative movement and stance target modifier |
| Cover | 0.24 | Incoming terrain, cover and water modifiers |
| Elevation | 0.14 | Levels gained relative to the starting position, capped at ±3 |
| Hazards | −1.15 | Heuristic route penalties for visible environmental and terrain hazards |
| Cost | −0.024 | Per inch spent |

Roles use printed damage, movement and SUAs. Preferred distances in hexes are Brawler 3, Sniper 14, Scout 5, Support 10, Transport 8 and Generalist 6. The balanced profile uses the table directly. Aggressive scales attack/range ×1.35 and defensive terms ×0.75. Defensive scales attack/range ×0.80 and defensive terms ×1.35. These are configurable prototype heuristics. The shipped weights and optional per-pilot GUID overrides are in `Assets/Battlefield/Presentation/Resources/MovementAi.json`. The Menu personality controls the default for pilots without an override. JSON personality values are 0 aggressive, 1 balanced and 2 defensive.

The planner caches nearest opponents and range utility per hex for one decision. It ranks feasible destinations cheaply before doing detailed scoring on up to eight per plan and three threats per position by default. The configurable limits are 20 destinations and six threats. Six facings are compared for units that use facing. VTOL sampling includes landing, low clearance, current altitude and one-level adjustments. One activation is processed after movement playback, at most once per update. Runtime timings are diagnostic and never alter selection. The shortlist and direct-fire estimates are tactical approximations.

Phase 4C compares each heat-tracking unit’s projected position with firing at OV 0 or cooling by forgoing weapon fire. The future heat burden uses 65% of the [shared heat-risk score](Combat_AI.md#phase-4c-heat-and-risk). Cooling is priced against its lost immediate weapon opportunity. Position forecasts use the existing incoming direct-fire samples and cache the nearby exit estimate per position and elevation. Future fire and shutdown costs are separate from this turn’s outgoing damage, incoming exposure and terrain hazards. A warm unit pays a 0.12 displacement margin before abandoning an otherwise equivalent position. Required withdrawal keeps its authoritative route priority and ignores the margin. The heat forecast evaluates the destination and known exposure. The original hazard term still evaluates transit, using visible terrain and no concealed mines. Combat independently evaluates all eligible OV once movement ends.

## Manual checks

- Open. Enable AI decisions in Menu and Detailed combat log. Hold or move Allied units and observe Enemy movement, facing, Hold choices and the handoff to manual combat. Look for the score breakdown, timing and rejected alternatives.
- Urban. Compare windows into streets and open ground, rooftop options and LOS around buildings.
- Mixed units. Watch the different vehicle, infantry, jump and VTOL routes and inspect committed movement. Try Aggressive and Defensive in repeat battles.
- Bridges. Compare movement on decks with nearby ground and check that low-clearance and occupied routes remain unavailable.
- Army Builder. Deploy a valid pair of forces. Check that enemy movement is automatic by default and that switching Enemy movement to Manual restores movement controls.
