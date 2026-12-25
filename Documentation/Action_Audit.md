# Tactical action audit

Reviewed local AS:CE corrected third printing and v7.02 errata. References use printed book pages and errata PDF pages. This is a catalogue for existing and future supported unit types. Later Phase 2 entries are sequencing proposals within the applicable roadmap scope, with exact subphases still open. Phase 2G is UI work. Phase 3 owns pilot data and interaction.

| Action | Timing and eligibility | Source and dependency | Milestone |
|---|---|---|---|
| Roll initiative, advance phase | Both sides at turn start, ties rerolled. Side handoff follows initiative | pp. 30–32, errata p. 2. Turn state | Existing |
| Ground, minimum movement, Hold | Eligible mobile unit, legal terrain and occupancy. Ground plan includes the minimum move exception. Hold spends activation | pp. 32–38, errata pp. 2–4. MV and facing | Existing / 2B.1 bar |
| Sprint | Optional ground mode. No other actions or objectives requiring an action. Passive equipment can still function | p. 38, errata p. 4. Current MV and scenario flag | 2B.1 |
| Jump | Jump MV, straight legal trajectory and unoccupied landing. No combining with ground movement | pp. 37–38, 68, errata pp. 3–4. Elevation ceiling and water | 2B.1 |
| Declare direct attack, choose target, skip | Eligible active side, firing arc, range and LOS. Sprint cannot attack | pp. 40–45, 68–70, errata pp. 6–7. Weapon profile, movement state | Declaration exists. Resolution later Phase 2 |
| Charge and DFA declarations | Movement intent before the physical attack. Eligible Ground charge or jump-capable BattleMech DFA, with target contact and success/failure positioning | pp. 45–46, errata physical-attack entries. Adjacent approach, binding movement declaration and target reservation | 2B.1 declarations; Phase 2C resolution |
| Standard or special melee | Combat attack choice. Same/adjacent as applicable in hex play, legal arc, eligible unit or MEL | pp. 45–46, 68 and MEL entry in SUA chapter. Contact and damage | 2B.1 declarations; Phase 2C resolution |
| Hull-down, fortify or hit the deck | Move/stance option for eligible unit and terrain. Advanced infantry posture rules are optional | pp. 38, 138–140, 168 and v7.02 Hull Down. State and terrain | Later Phase 2 optional rules |
| Choose OV with weapon attack | Eligible heat-tracking unit with OV; use supported range, OVL where applicable. No physical or SUA damage augmentation | pp. 52–53 and OVL. Damage and heat | Later Phase 2 heat |
| Deliberate overheating | A surviving ’Mech may declare once in the final End step after normal heat resolution | AS:CE pp. 52–53, v7.02 p. 11 | 2H.1, enabled by default |
| Shutdown and restart | Heat reaching S causes automatic shutdown; cooling rules restart a unit that began the End phase shut down | pp. 52–53. Heat, effects and eligibility | Later Phase 2 heat |
| Spot and indirect fire | Eligible friendly spotter with LOS and qualifying timing; IF attack uses profile and spotting rules. Sprint cannot spot | p. 41, IF p. 78 and v7.02 IF/Sprint. LOS and attack actions | 2E.5 ground spotters and IF |
| Active attack SUAs | Select alternate profiles and targets within their declaration limits | pp. 40–47 and 75–91, applicable v7.02 entries | 2E.5 weapon profiles. 2E.6 TAG, Narc and on-board artillery. |
| Mount, dismount and carry | Eligible unit and transport capacity, legal stacking, timing and deployment. Sprinting transports cannot embark/disembark | pp. 38–39, IT and MEC entries, errata p. 4 and seventh-printing transport entries | Phase 2E.4 ground transport; see matrix below. |
| VTOL movement and altitude | Eligible v unit. Select the desired absolute level or landing, lock waypoints and confirm facing. Landing on prohibited woods or non-AMP water risks a crash. | pp. 35–38, 68–70 and v7.02 pp. 2–4. Separate altitude and voluntary or motive-system crash state | 2E.2 |
| Artillery and fire support | Declare legal unit artillery against a point or direct target. Off-board volleys and support assets follow their scenario rules | pp. 47, 54–56, 151–155 and applicable errata | 2E.6 on-map artillery with off-board timing for long shots. Scenario off-map placement remains deferred. |
| Electronic warfare actions | Use eligible End Phase mode changes or select an eligible probe contact | pp. 75–91 and 161–163. Range, network and ability state | 2E.6. |
| Stealth, searchlights, bridge deployment and clearance | STL toggles in End for eligible non-infantry. Apply SRCH timing in visibility rules. BRID deployment takes a turn without movement. Mine clearance requires a qualifying source/profile | STL p. 79, BRID pp. 83–84, SRCH p. 90, minefield rules p. 168 onward. Visibility, terrain and eligibility | Later Phase 2 SUA/optional |
| Eject, abandon, or self-destruct | Scenario/optional ejection or abandonment for eligible crews. BT is a Combat substitute only on equipped units. Broader self-destruction uses its separate optional rule | BT pp. 83–84, self-destruction p. 127, ejection p. 161 onward. Pilot survival, unit removal and damage | Later Phase 2 optional / Phase 3 personnel |
| Alternate munitions and mine actions | Battle setup enables fitted ammunition and eligible attacks. Mines require a separate hazard system. | pp. 54–56, 143–150, 168 and replacement tables | [Phase 2F.1](#phase-2f1-ammunition-matrix) for supported profiles |
| SPAs and SCAs | Passive SPAs resolve automatically. Human TRO and Swordsman appear when their choices are legal. Lucky and Tactical Genius require decision windows. | pp. 92–104, v7.02 pp. 20–21, 27. [Phase 2F.2](#phase-2f2-spa-matrix) | SPA prototype in 2F.2. SCA and pilot customization remain separate. |
| Edge and Edge abilities | Configurable campaign/pilot resource and spend timing only for supported abilities. Do not equate every SPA or reroll with a general Edge command | Approved Campaign Rules personnel section and future Draconis Reach verification. Pilot state and roll hooks | Phase 3 data / campaign integration |
| Spend BSP, counter support and place scenario assets | Scenario-authorized pool, purchase and timing. Choose attack, defense, or setup asset according to support rules | pp. 54–56, replacement BSP tables. Scenario and campaign support budget | [Phase 2F.3](#phase-2f3-bsp-matrix) |
| Withdrawal and retreat | Scenario/legal voluntary exit, or mandatory behavior under an enabled forced-withdrawal rule. Keep campaign consequences separate | p. 126, withdrawal/exit errata where applicable and approved Campaign Rules. Map exits, conditions and campaign integration | [2H.3 tactical retreat](#phase-2h3-tactical-compliance) implemented. Mission and campaign scoring remain separate. |
| Scenario interactions and special declarations | Objectives, scanning, pickup, demolition or specialty actions only for the relevant scenario/SUA. Sprint cannot perform actions beyond movement | pp. 126–135, p. 38 errata, ability-specific chapter. Scenario and action eligibility | Later Phase 2 scenario, Phase 5 editors |

## Voluntary shutdown

The reviewed AS:CE core heat rules and local errata establish automatic shutdown at S and restart during cooling. They explicitly allow a BattleMech to declare deliberate overheating in End. That can contribute to shutdown through the heat rules. No independent voluntary shutdown or manual restart command was verified for the supported ruleset. A scenario exception would need an explicit source or owner-approved override.

## Integration boundaries

Passive AMS, ordinary ECM/C3 effects, CASE, passive ability modifiers and automatic heat/shutdown effects do not create selectable actions. Optional equipment modes belong in future SUA/action menus once they have eligibility and execution handlers. Current action definitions expose only implemented commands. Charge/DFA use the normal movement cost search, with a separate contact endpoint and facing check. Ordinary moves continue to reject occupied landings.

## Phase 2C physical attack handoff

| Attack | Official timing and eligibility | Damage and critical effects |
|---|---|---|
| Standard | Combat, Mech or ProtoMech, within firing arc. AS:CE p. 46 as corrected in v7.02 p. 8 requires 1 inch horizontal and within 1 inch vertically in miniature play. Use p. 68 for hex contact. MEL-equipped units use MEL instead of Standard. | Size. Apply normal critical triggers from pp. 49–51. |
| MEL | Combat, MEL-equipped eligible Mech, ProtoMech or vehicle. Within the firing arc. Miniature play uses 2 inches with elevation difference added to distance. Hex play already caps physical attacks to same or adjacent hexes. | Size +1. Apply normal critical triggers. |
| Charge | Declare against an already-moved target in Movement, with legal Ground contact and one special physical declaration per target per turn. Once declared it is binding. Mechs and eligible vehicles only. | v7.02 p. 9 replaces the distance formula with Size + floor(TMM/2). On a hit, self-damage is floor(TMM/2) plus 1 against Size 3+. A miss deals no self-damage. |
| DFA | Same declaration window and target reservation as Charge. Jump-capable Mech with sufficient legal Jump MV to contact a non-airborne target. | Charge damage +1, adjusted by +1 for JMPS2+ or −1 for JMPW2+. A successful DFA grants a critical check through armor. Attacker takes its Size on success or Size +1 on failure. AS:CE p. 46 and v7.02 pp. 9, 15. |
| Anti-Mech | Combat, infantry or battle armor with AM against ground, landed VTOL/WiGE or grounded aerospace at base contact. AS:CE pp. 46, 68, 76. | 2E.3. Short damage plus applicable HT. At least one point of heat or damage grants a critical check through armor against eligible targets. |

A unit gets one physical attack type per turn and cannot combine it with a weapon attack. Sprint and movement by VTOL, WiGE or aerospace modes preclude physical attacks. Use Skill and the physical rows of the corrected attack table, preserving movement and terrain modifiers. Verify any type-specific arc exceptions before enabling them. In hex play AS:CE p. 68 allows physical attacks at same or adjacent hexes, defines adjacent base contact within one elevation level, and allows weapon fire at contact subject to other rules. The owner selected the p. 68 one-level hex contact limit for MEL in Phase 2C. Legal same-hex stacking by unit type remains deferred. Ordinary occupancy remains exclusive, and Phase 2B.1 does not introduce target-hex landing or displacement. The earlier success/failure positioning entry is a dependency to verify, not permission to invent a relocation rule.

Phase 2B.1 validates an already-moved opposing BattleMech and reserves it when Space commits the approach. Choose the cheapest legal unoccupied adjacent hex, with stable direction tie breaking and facing toward the target. Standard uses adjacent contact within one elevation level. Phase 2C uses the same one-level contact limit for MEL. Same-hex stacking and other unit types remain future work. Standard/MEL also enters the combat queue. Phase 2C resolves typed declarations at the acting side’s combat handoff and stages the results for Phase 2D.

### Phase 2C.1 contact selection and progression

Choose the moved enemy first, then choose among legal unoccupied adjacent hexes. AS:CE pp. 45–46 and 68, with v7.02 pp. 8–9, still govern movement type, reach, contact, elevation, facing and binding declaration. The selected route still faces the contact hex. This replaces automatic cheapest-endpoint selection in the interface. Phase handoff scans weapon, building and Melee options regardless of selection. Pending Charge/DFA declarations resolve through the normal handoff even if the side has no further actions. MAR split-fire controls remain scheduled for 2G.

### Action bar dependencies

- Indirect Fire and spotting (AS:CE p. 41, IF p. 78, v7.02 entries): select a spotter with LOS and legal availability, record its target and attack timing, and apply spotter firing and movement modifiers. Sprint cannot spot.
- REAR (p. 79) is an attacker rear-arc weapon profile, distinct from the target rear-hit damage bonus (pp. 48–49). Keep profile, arc and attack target separate.
- Multiple targets (p. 175, v7.02 replacement): MAR allows two targets with damage and SUA assignment before rolls, plus a secondary-target TN penalty. Keep this a ruleset-dependent declaration editor.
- OV (pp. 52–53, OVL p. 79) belongs to eligible weapon declarations and generates heat. Deliberate overheating belongs in End and gives no attack bonus. Active SUAs require a profile or phase-specific action, with passive effects applied by the simulator.

### Resolution modes and implementation order

1. Extend typed contact declarations with outcome and critical metadata, preserving target reservations and movement legality.
2. Resolve Standard 2d6 attacks and critical triggers through staged outcomes. Preserve simultaneous eligibility and add deterministic tests for self-damage and AM/DFA checks.
3. Add official MAR (p. 175, v7.02 replacement). Roll independently per weapon damage point, aggregate by attack, and keep physical and area-effect attacks single-roll. Apply damage reductions and critical opportunities at the specified aggregation step.
4. The owner approved Dual-Factor in [Game Design](Game_Design.md#02--tactical-rules). Use one shared pilot d6, an independent d6 per damage point, the 0* 4+ check, and at most one natural-12 trigger per target per attack. Physical attacks stay single-roll. The MAR split-target rule applies only to MAR.
5. MAR's simulation accepts a pre-rolled two-target standard weapon allocation. A split-fire HUD, special weapon allocations, SPA exceptions, indirect fire and OV/heat remain later declaration work.

### Phase 2D damage and heat

BattleMech damage, critical checks/effects, self-damage, OV and heat now resolve using the Phase 2D [rules notes](Rules_Reference.md#phase-2d-damage-critical-hits-and-heat). End removal is independent of particle playback. The attack panel exposes legal weapon OV only. HT, deliberate overheating, building CF and active SUA declaration controls retain their later dependencies.

### Phase 2D.1 critical readouts

AS:CE pp. 49–50 and v7.02 pp. 10–11 confirm that the second BattleMech engine hit destroys the unit. Only the engine counter has a fixed limit of two. Fire control, movement and weapon counters have no fixed limit. Movement modifiers reach a floor, and weapon damage steps through 1, 0* and 0. An inapplicable critical converts to one point of damage without generating another critical check. The readout keeps those effect floors separate from critical hit limits.

### Phase 2D.1 destination-first Charge and DFA

AS:CE pp. 45–46 and 68, with v7.02 errata pp. 8–9, govern Movement declaration, the target's completed movement, base contact and Charge/DFA eligibility. The presentation stages a legal approach to an unoccupied yellow hex before choosing the enemy. Position, final facing and the attack declaration commit together during Movement on one eligible enemy click. This preserves the existing one-level adjacent contact, facing toward the chosen enemy and one special physical reservation per target. The approach only borrows the normal Ground or Jump planner. Sprint and minimum movement cannot qualify a Charge. Staging does not consume the activation, and protects it against replacement or repeated movement. These controls supersede the earlier target-first workflow.


## Phase 2E.1 ground action applicability

Ground, optional Sprint and Hold use the shared planner for tracked, wheeled and hover combat/support vehicles. Vehicles can declare Charge in Movement and can select Melee in Combat only with MEL; they have no Standard physical attack, DFA, Jump or OV. IndustrialMechs use the Mech action set, gated by their own profile. Crew stun blocks both activations for one turn. [Rules Reference](Rules_Reference.md#phase-2e1-ground-units) records the local sources and the implementations of passive AFC/BFC, ARS, ORO and SEAL. See the later matrices for amphibious movement, turret actions, flight, infantry actions, transport and active SUAs.

## VTOL SUA implementation matrix

| SUA or mechanic | Source and scope | Phase 2E.2 status |
|---|---|---|
| AMP | v7.02 p. 3 for VTOL landings. AS:CE pp. 35–36, 76 and replacement pp. 199, 207 for ground vehicles. | VTOL landings and tracked/wheeled surface movement implemented. The ground rate uses the specific replacement table footnote. |
| ARS | AS:CE pp. 50–51, 77. Subtract 1 from the vehicle motive check. | Implemented. A VTOL uses +2 before ARS. |
| AFC / BFC | AS:CE pp. 76–77 and replacement attack modifiers p. 200. Support vehicle fire-control quality. | Existing modifiers reused for VTOL support profiles. |
| MEL | AS:CE pp. 45–46, 68; v7.02 pp. 8–9. Vehicle requires MEL and may not have used VTOL movement this turn. | Existing physical declaration, with airborne and flight-use gates. |
| FLK | AS:CE p. 78; v7.02 pp. 15, 26–27. Narrow misses against airborne units or units that used VTOL, WiGE or thrust this turn. MAR requires point designation. | Implemented for Standard and MAR, with the approved Dual-Factor adaptation. Automatic when unambiguous. The allocation model preserves exclusive roll reservations for future manual HT and ammunition choices. |
| BOMB / VTOL strafing | AS:CE pp. 173–174 and v7.02 p. 26. Optional flight-path declarations and special attack resolution. | Deferred with alternate attack profiles and area effects. |
| Transport, spotting and electronic warfare | AS:CE pp. 38–41, 75–91 and applicable errata. | Ground transport implemented in 2E.4. See the 2E.6 matrix for electronic warfare and designation. |

## Infantry and Battle Armor SUA matrix

| Ability | Source | Status |
|---|---|---|
| AM | AS:CE pp. 45–46, 49, 68, 76; v7.02 p. 8 | Implemented via the physical action, including contact, target eligibility and critical trigger. |
| STL | AS:CE p. 79 and replacement attack table p. 200 | Passive battle armor weapon defense implemented. |
| HT / FR | AS:CE pp. 46, 49, 52–53, 78 | Short HT and target immunity apply to AM. Regular HT declarations and assignments are implemented in 2E.5. |
| JMPS / JMPW | AS:CE pp. 38, 78; v7.02 p. 15 | Existing Jump TMM adjustments apply to eligible infantry profiles. |
| UMU / SUBS / SUBW | AS:CE pp. 35–36, 43, 79–80 and replacement pp. 199–200, 207 | 2H.1. Shore entry/exit uses Ground and swimming uses a separate activation. Depth and TMM are tracked independently of VTOL altitude. |
| CAR / IT / MEC / XMEC | AS:CE pp. 38–39, 77–78 and applicable errata | Implemented in 2E.4. See transport matrix below. |
| IF, ECM and remaining weapon/equipment SUAs | AS:CE pp. 41, 76–91 and applicable errata | IF implemented in 2E.5. See the 2E.6 matrix for electronic equipment. |

## Phase 2E.4 transport

| SUA or action | Source | Status |
|---|---|---|
| CAR / IT | AS:CE pp. 38–39, 77–78; v7.02 pp. 4–6 | Board from contact with 2 inches remaining. CAR is cumulative against IT. Disembark after carrier movement into a legal contact hex and optionally move at half MV. |
| MT | AS:CE pp. 39, 66–67, 83 and v7.02 pp. 5–6 | Typed Mech bay with slot and door limits. Shared boarding, deployment and internal destruction rules. |
| CT | AS:CE pp. 39, 84; v7.02 p. 17 | Prebattle non-Mech CT-to-IT conversion at half the tonnage. Unconverted capacity retained. Packaged payloads and logistics remain deferred. |
| MEC / XMEC / OMNI | AS:CE pp. 38–39, 48–49, 78, 86 and corrected p. 200; v7.02 pp. 4–6 | Single external squad, OMNI gate for MEC, non-OMNI XMEC movement penalty, no airborne transport while mounted, hit diversion and emergency evacuation. |
| PAR | AS:CE p. 38; v7.02 p. 4 and corrected p. 200 | Airborne ground transport drop eligibility and modifier. Optional Dropping Troops remains deferred. |
| Load / Unload / Finish unloading | Movement, AS:CE pp. 38–39; v7.02 pp. 4–6 | Keys 7/8/9. Repeat Load to cycle compatible bays. Repeat Unload to cycle deployable passengers. Ending the unload window returns control to normal activation order. The VTOL airlift boards while landed and can deploy its jump-capable BA while airborne. |

See [Rules Reference](Rules_Reference.md#phase-2e4-ground-transport) for the hex adapter and damage grouping.

## Phase 2E.5 offensive and defensive SUA matrix

| Ability | Local reference | Implementation and dependency |
|---|---|---|
| HT / FR / FLK | AS:CE pp. 48–49, 52–53, 78, 175; v7.02 pp. 15, 26–27 | HT on hits, HT-only at unsupported damage ranges, FR immunity, heat-to-damage and FLK near hits. Exclusive MAR allocations and the approved Dual-Factor adaptations. |
| IF / spotting | AS:CE pp. 41, 68, 78; v7.02 pp. 6–7 | Per-target spotter registration, 21-hex limit, source and spotter modifiers, deferred spotter firing modifier at resolution. Automated best legal spotter in the panel and explicit spotter in simulation. |
| AC / LRM / SRM | AS:CE pp. 83, 86, 90, 143–150; v7.02 pp. 23–24, 27 | Selectable weapon profiles. Fixture loadouts provide Precision, heat-seeker and Inferno in Standard/MAR. Other optional rounds and ammunition inventory remain separate. |
| REAR / TUR / TOR | AS:CE pp. 41, 79, 175; v7.02 pp. 16, 27 | Separate attack profiles. Linked forward/REAR and forward/TUR split declarations in simulation. No mixed-profile editor, embedded turret weapon selection or combined TOR attack in this HUD. |
| AMS / SHLD | AS:CE pp. 44, 76–77 and replacement p. 200 | Directional AMS and turret exception. Shield damage/attack TN modifiers. See [Phase 2H.2](#phase-2h2-reactions-ammunition-and-split-fire) for PNT and RAMS. |
| BRA / RCA / RFA / IRA / REL | AS:CE pp. 83, 86, 88; v7.02 pp. 16–17, 32 | Specialized armor, armor loss at End, missile/flak/energy/physical effects and laser bypass. |
| ARM / BHJ / BHJ2 / BHJ3 / CR | AS:CE pp. 76–77, 83–84, 88 | First critical prevention, hull sealing, armor regeneration and critical roll modifiers. |
| STL / TSM / I-TSM | AS:CE pp. 78–79 | Passive range and type modifiers, heated TSM movement and melee, industrial physical attack changes. Network state and active STL toggle remain deferred. |

The detailed shot panel cycles legal weapons and edits available HT/FLK point assignments. Manual target selection starts in Direct, including when only an indirect shot is legal. The eligible-target shortcut can select a legal alternate. Confirm with the existing check or Space.

## Phase 2E.6 electronics and artillery matrix

| Capability | Local source | Status |
|---|---|---|
| ECM / LECM / AECM / WAT | AS:CE pp. 77–80, 161 and v7.02 p. 15 | Coverage, overlap, End-mode changes for eligible suites, Angel split, shutdown and transport gates. |
| PRB / LPRB / BH | AS:CE pp. 78, 82–83, 157–158 and v7.02 pp. 13–14, 24 | Range-limited scans with hostile ECM and Bloodhound resistance. Watchdog provides the six-hex LPRB range. Existing visible information only. |
| C3M / C3S / C3BSM / C3BSS / C3I | AS:CE pp. 80–81 and v7.02 pp. 16–17 | Configured single-master and peer networks, eligibility, link jamming and range-modifier sharing. |
| TAG / LTAG / semi-guided | AS:CE pp. 41, 90, 150 and v7.02 pp. 6, 24, 33 | Additional attack, successful designation or fallback spotting and compatible equipped weapon attacks. |
| CNARC / SNARC / INARC | AS:CE pp. 86–87 and v7.02 pp. 17–18 | Additional beacon attacks, persistent missile bonus and ECM suppression. |
| ARTX | AS:CE pp. 44, 47, 68, 82–83 and v7.02 pp. 9–10, 27 | On-board profiles, direct and indirect targeting, burst preview, friendly fire and seeded scatter. |
| Long artillery and Arrow IV homing | AS:CE pp. 151–153 and v7.02 p. 24 | On-map shots beyond 42″ use scheduled impacts. Homing uses arrival-turn friendly TAG and a single target. Guide chooses among multiple valid designations. |
| Advanced support | AS:CE pp. 87–89, 151–154 | Remote sensor objects, emergency/advanced networks, scenario off-map placement, counter-battery, other payloads remain deferred. The PNT/RAMS controls appear in [Phase 2H.2](#phase-2h2-reactions-ammunition-and-split-fire). |

## Phase 2E.7 compliance review

| SUA group | Verified behavior and remaining scope |
|---|---|
| Ground, VTOL, infantry, physical | ARS, AFC/BFC, MEL, AM, STL, JMPS/JMPW and the implemented terrain and facing rules use the existing unit type and attack gates. VTOL AMP covers water landings. Ground AMP uses the tracked/wheeled surfaced rate from the replacement p. 199 table (2H). UMU with SUBS/SUBW modifiers is implemented in 2H.1. Strafing and bombing remain deferred. See the 2F.5 and 2H rows for building occupancy. |
| Transport | CAR, IT, CT conversion, MT, MEC/XMEC, OMNI and PAR remain as listed above. Area artillery now applies each exposed rider's own armor effects independently of its carrier. Internal passengers remain excluded from the blast. Packaged cargo, external bulk cargo and aerospace bays remain deferred. |
| Offensive and defensive | Reviewed FLK, HT/FR, IF, AC/LRM/SRM, REAR/TUR/TOR, tested ammunition profiles, AMS/SHLD, specialist armor, TSM/I-TSM and critical effects against the listed sources. The MAR split and linked REAR declarations are exposed in the 2G UI. Other ammunition, combined TOR, point-defense allocation and optional weapon reactions remain deferred. |
| Electronics | WAT now uses LPRB range while preserving its full ECM. Configured standard/boosted C3 and C3I retain their range-only benefits. TAG/LTAG and Narc retain their normal supplementary timing. Hidden contacts and advanced network hierarchies remain deferred. |
| Artillery | Airborne Arrow IV preserves the launch TN modifier on delayed conventional fire. Air-launched homing requires a ground target at impact. The on-board classification resolves the 35–42 inch boundary for on-map homing (2H). Scenario off-map placement, counter-battery, other payloads and point defense remain deferred. |

Standard and MAR use the local rules listed in [Rules Reference](Rules_Reference.md#phase-2e7-mixed-unit-compliance). Dual-Factor remains a project rule. No 2F rules were added.

## Phase 2F.1 ammunition matrix

| Ammunition | Eligibility and effects verified in the prototype | Local rule |
|---|---|---|
| AC Precision | TMM 2+ allows an AC-rated near hit on a miss by at most two. The roll and TN stay intact for other effects. | AS:CE p. 145, v7.02 p. 23 |
| AC Flak | AC rating supplies the FLK component of the normal attack against airborne targets or units that used qualifying air movement, including landed units. Uses the existing FLK resolution and exclusive point designations. | AS:CE pp. 78, 145, 175, v7.02 pp. 15, 23, 27 |
| AC Armor Piercing | +1 TN on applicable AP shots, minimum one after Standard damage reduction, and a separate 10+ gate for a critical. MAR and Dual-Factor reserve two points for each AP roll. Protected target categories use ordinary AC. | AS:CE p. 145, v7.02 p. 27 |
| AC Flechette | Dedicated AC profile doubles damage against conventional infantry in Standard and halves it elsewhere. Point methods retain both reserved rolls against conventional infantry and discard one elsewhere. Wounded woods and jungle await the terrain damage system. | AS:CE p. 145, v7.02 pp. 23, 27 |
| LRM or SRM heat-seeker / Listen-Kill | Heat-seeker permits a miss by up to two at Heat 1+. Listen-Kill permits a one-point miss under undated sandbox rules. Dated scenarios need the 3037–3039 era restriction. | AS:CE p. 149, v7.02 pp. 23–24 |
| LRM or SRM Dead-fire | Adds one damage to the equipped special profile and shortens its useful range by one bracket. | AS:CE p. 149 |
| LRM Semi-Guided | A friendly successful TAG in the same turn permits a miss by at most two. Both direct LRM and supported indirect fire use the equipped ratings. Narc bonuses do not combine with alternate missiles. | AS:CE pp. 149–150, v7.02 p. 24 |
| SRM Inferno | Converts points from normal attack damage up to the equipped SRM rating. The slider controls the conversion. Existing heat immunity and heat caps apply; a separate ordinary SRM attack remains available. | AS:CE p. 149, v7.02 p. 24 |
| LRM or SRM Magnetic Pulse | Dedicated zero-damage missile attack against eligible targets. Hit gives +1 weapon TN during the following turn. Multiple hits do not stack. | AS:CE p. 149 |
| SRM Tandem Charge | A successful applicable hit gets a separate 10+ critical gate. Conventional infantry reduce damage by one, while battle armor receives normal SRM damage without the gate. | AS:CE p. 150 |
| Artillery Cluster | Eligible Arrow IV, Long Tom, Sniper and Thumper expand the impact template. Reduced core and separate fringe damage, including 0*. Misses use existing artillery scatter. | AS:CE pp. 143–144, 146 |
| Artillery Copperhead | Eligible gun artillery uses the TAG-guided homing workflow. Single target, no scatter and the parent gun's damage. | AS:CE pp. 144, 146, 152–153 |
| Artillery Flechette | Eligible Long Tom, Sniper and Thumper keep the parent template and scatter. Double damage against conventional infantry, zero against other units. Terrain damage remains deferred. | AS:CE pp. 144, 146 |
| Other payloads | See [Phase 2H.2](#swarm-and-swarm-i) for Swarm/Swarm-I, Tracer and illumination. Smoke, Inferno IV, Anti-TSM, Mine Clearance, Thunder and Thunder-Active still need fire, smoke or minefield integrations. Air-Defense Arrow IV needs air-to-air combat. | AS:CE pp. 143–150, 166–169 |

The rule defaults on as of Phase 2F.2. Each fixture records its fitted payload. Only one alternate is used per attack. The prototype selects dedicated weapon profiles in the existing firing mode selector and uses the existing artillery preview for payload selection. Combined whole-weapon adjustments, mixed alternate loads and split-target alternate ammunition allocation are outside the current picker. Standard Arrow IV Homing and intrinsic FLK remain available under their existing rules.

## Phase 2F.2 SPA matrix

| SPA | Points | Implemented effect and restrictions | Local rule |
|---|---:|---|---|
| Jumping Jack | 2 | BM/IM weapon attacks after jumping use +1 attacker movement TN. Jump range, TMM and physical modifiers are unchanged. | AS:CE p. 97, v7.02 p. 20 |
| Sniper; Range Master | 3; 2 | Direct-fire Sniper reduces Medium/Long modifiers. Range Master selects Medium or Long, raises Short TN and uses the printed combined table with Sniper. | AS:CE pp. 98–99 |
| Sandblaster; Cluster Hitter | 2; 2 | Sandblaster increases damage of a standard attack when the unit has a qualifying specialty. Cluster Hitter adds one to a qualifying stationary weapon attack. Damage changes precede point-roll budgets. | AS:CE pp. 93, 98, v7.02 pp. 20, 27 |
| Marksman; Sharpshooter | 2; 4 | Stationary weapons gain an extra critical check on actual margin 3+. Marksman halves damage. The first roll alone can trigger it for MAR or Dual-Factor. | AS:CE pp. 97, 99, v7.02 p. 27 |
| Human TRO | 1 | Contextual weapon declaration spends one use per scenario after confirmation. A hit on an eligible unit with a critical table adds a separate critical check. | AS:CE p. 97 |
| Melee Specialist; Melee Master | 1; 2 | BM/IM physical TN −1 and half Size in extra damage rounded up, respectively. Each applies to Charge and DFA. | AS:CE p. 98 |
| Fist Fire; Zweihander | 2; 2 | BM/IM standard or MEL physical damage increases by half effective Short damage rounded up, or by one. | AS:CE pp. 96, 101 |
| Dodge; Swordsman | 2; 2 | BM/IM Dodge gives opposing physical attacks +2 TN. Swordsman requires MEL and chooses +1 damage or a separate critical on a hit. | AS:CE pp. 95, 100 |
| Hopper; Natural Grace | 1; 3 | BM/IM Hopper ignores the first movement critical's effect and retains its count. Natural Grace opens weapon arcs while rear vulnerability remains. The ultra-heavy terrain and building movement benefit awaits those terrain rules. | AS:CE pp. 97–98 |
| Forward Observer; Oblique Attacker; Oblique Artilleryman | 1 each | Forward Observer waives the spotter firing penalty and can spot repeated artillery shots at one point. Oblique Attacker grants IF TN −1 with a spotter or +2 in place of spotter-derived modifiers without one. Oblique Artilleryman applies −1 TN to indirect and off-board artillery. | AS:CE pp. 41, 96, 98, v7.02 pp. 20, 31 |
| Speed Demon | 2 | Ground or VTOL movement +2 inches, sprint +4 inches and unchanged TMM. | AS:CE p. 99 |
| Maneuvering Ace; Foot Cavalry; Mountaineer | 2; 1; 3 | Existing hex movement pays lower woods, rough or elevation surcharges as applicable. Foot Cavalry is conventional foot infantry only and gives +2 inches. Unit movement restrictions still apply. | AS:CE pp. 97, 100–101 |
| Multi-Tasker | 2 | MAR simulation ignores the secondary target penalty. The split-fire HUD exposes the MAR waiver. Standard successive half-damage attacks remain deferred. | AS:CE p. 98, v7.02 p. 27 |

Local AS:CE pp. 29 and 92 establish eligible skill grades, counts and SPA budgets. The prototype checks those costs on loadouts. Test pilots are deliberately preassigned more densely than the book's suggested one-in-four scenario mix. No pilot recruitment or campaign pricing changes.

Deferred SPA groups

- [Phase 2H.2](#phase-2h2-reactions-ammunition-and-split-fire) adds Lucky and Float Like a Butterfly for supported combat rolls. Combat Intuition, Street Fighter and Tactical Genius still need early activation or commander/initiative windows.
- Animal Mimicry, Antagonizer, Blood Stalker, Demoralizer, Iron Will and Headhunter need animal movement, compulsory behavior, morale or commander state.
- Cross-Country, Stand-Aside, Slugger, Environmental Specialist, Sure-Footed and Terrain Master variants other than Mountaineer need dedicated path, occupancy, equipment or terrain rules. Drag Racer costs 1 and Forest Ranger costs 3 under v7.02 p. 20.
- Dust-Off, Golden Goose, Ride the Wash, Shaky Stick and Wind Walker await their specific flight, air-to-ground pass or control-roll rules. Eagle's Eyes and Human TRO's identification effect await hidden information and related systems. Heavy Lifter awaits external cargo. Light Horseman and Heavy Horse await beast mounts.
- Hot Dog needs an independent Heat 4 and shutdown representation. Urban Guerrilla needs urban deployment and reinforcements. Weapon Specialist's near-miss damage needs point-roll treatment beyond the current attack profiles. Oblique Artilleryman's counter-battery effect awaits counter-battery support.

## Phase 2F.3 BSP matrix

AS:CE pp. 54–56 and v7.02 pp. 11–12 govern support. The owner approved using the full corrected Air Cover table for both cover types.

| Support | BSP | TN | Timing and effect |
| --- | ---: | ---: | --- |
| Light / Heavy Strike | 2 / 3 | 5 / 6 | Declare against one eligible enemy in Combat. Deal 1 / 2 damage on a hit. |
| Light / Heavy Bombing | 3 / 4 | 5 / 7 | Choose an impact hex. Deal 1 / 2 damage within one hex of impact. Scatter on miss. |
| Strafing | 5 | 7 | Choose five straight hexes. Roll separately for each eligible unit on the ground, friend or foe. Deal 2 damage on a hit before RFA. |
| Light / Heavy Air Cover | 1 / 2 | See below | Optional defender reaction before an incoming air-support attack rolls. Success spends both support purchases and cancels the attack. |
| Thumper / Sniper / Long Tom | 2 / 3 / 5 | 7 / 8 / 9 | Pick a Combat impact hex without LOS. Deal 1 / 2 / 3 within one hex. Long Tom deals 1 in the second ring. Scatter on miss. |
| Light / Medium / Heavy Minefield | 0.5 / 2 / 4 | 9 / 8 / 7 | Place a non-overlapping field with a two-hex radius at setup. Deal 1 / 2 / 3 on entry or landing. A miss leaves the field active. |

| Air Cover | Light Strike | Light Bombing | Heavy Strike | Heavy Bombing | Strafing |
| --- | ---: | ---: | ---: | ---: | ---: |
| Light | 3 | 4 | 9 | 11 | 11 |
| Heavy | 9 | 9 | 5 | 6 | 6 |

The scenario budget is separate from pilot training or PV. Choose a published support tier for the test scenario, then buy, place and lock each side's purchases before initiative. Hidden Units minefields remain deferred. See [BSP rules and digital mapping](Rules_Reference.md#phase-2f3-battlefield-support).

## Phase 2F.4 environmental matrix

| Condition or hazard | Implemented timing and interactions | Authority |
| --- | --- | --- |
| Heavy fog, blowing sand, rain/downpour, snow/sleet/blizzard, dusk through pitch black | Combine published attack modifiers with wind, smoke and EMI. BattleMech/SRCH darkness exemptions and an End-step searchlight toggle use the actual target hex. | AS:CE pp. 58, 61–64, 90 |
| Prevailing wind 0–4 | Infantry movement reductions and emergency move/attack restrictions; force 3/4 attack modifiers and force 4 exposed infantry damage. Explicit wind controls one-hex smoke trails up to three hexes. | pp. 63–64, 167 |
| Hot/cold and gravity | Heat surcharge for overheat, cold relief, non-heat unit movement penalty, five-turn conventional infantry damage, rounded ground/jump/flight MV and third consecutive low-gravity overuse MP hit. | pp. 62–64 |
| Thin, thick and very thick air; local/global EMI | Hover and VTOL allowance adjustments. EMI disables probes in its area, doubles active ECM/ECCM coverage from affected emitters and adds +2 to applicable weapons. | pp. 61–62; v7.02 pp. 12–13 |
| Solid ice and corrosive pools | Ice uses clear surface clearance and adds movement cost except for hover. Pools retain water entry restrictions, apply contact and travel damage, and use BattleMech/SEAL exceptions. | pp. 48, 58–59; v7.02 pp. 12–13 |
| Fire and smoke | Dedicated scenario switch. Fire/Inferno and accidental ignition, one-turn fires on hexes without terrain factors, immediate damage or End heat, FR protection, adjacent spread, drift, dissipation and qualifying blast extinguishing. Smoke uses the established elevation and border LOS rules. | pp. 58, 68–70, 166–167 |

Terrain-Factor conversion, fire jumping across barriers, deliberate terrain targeting and infantry firefighting remain open. Random/variable weather, earthquakes and tornadoes require event and changing-terrain support. Breakable ice, magma, bogging, vacuum/trace exposure and the optional Concealing Unit Data spotting limits are outside the supported fixture set. Building and CF interactions remain in 2F.5.

## Phase 2F.5 buildings and urban terrain

| Mechanic | Implemented | Source |
| --- | --- | --- |
| Structure profiles and Construction Factor | Light, medium, heavy, hardened, heavy Castle Brian and hardened Castle Brian. Footprint shares CF and a single size capacity across interiors and roof. Walls are authored as independent two-inch breach segments. | AS:CE pp. 72–74 and v7.02 pp. 13–14; replacement Buildings Table |
| Movement and occupancy | Phase 2H adaptation: one infantry or BA interior slot per footprint, on its highest interior floor. Load uses normal infantry movement to enter; Unload uses normal ground movement to leave. No interior floor selector or traversal. Rooftop routes and one-unit-per-hex occupancy remain in force. | pp. 32, 68, 72; errata pp. 12–14; replacement movement tables |
| LOS, cover and attacks | Building elevations affect LOS. Direct building attacks use immobile TN. Interior infantry and BA can engage across a shared boundary only when their absolute floor elevations match. Outside attacks target the building to damage an interior occupant. Keep building absorption and redirect absorbed damage to CF where applicable. Walls absorb qualifying adjacent shots. Covers building melee, artillery and BSP blasts. | pp. 40, 45–49, 68–74; v7.02 pp. 6–7, 13–14 |
| Collapse and hazards | CF depletion or load overload creates rubble, or ultra-rubble for Castle Brian. Collapse destroys infantry and BA inside; rooftop occupants take normal collapse damage with the rooftop point. Fire consumes two CF per burning structure in End. | pp. 60, 74, 166–167; rooftop owner ruling |
| Deferred | Armed building profiles, aerospace hangar movement, direct charges and DFA against structures without a defined target size, building-specific objectives, skids and other unimplemented terrain conversion. Full map editing remains in Phase 5. | pp. 72–75 and optional scenario/terrain rules |

## Phase 2F.5 bridge and water additions

| Mechanic | Implemented | Source |
| --- | --- | --- |
| Permanent bridge | Shared CF across its footprint. Ground and rooftop access, above/below clearance, structure attacks, area damage and current-CF overload. Each falling deck occupant uses the actual vertical drop or is destroyed in prohibited terrain. | AS:CE pp. 35, 40, 56, 68, 70; v7.02 pp. 6, 13–14; replacement Movement Cost Table |
| Bridge planning and inspection | The apostrophe action cycles reachable elevations. Before a waypoint, it prefers the chosen level in the ordered list of legal surfaces for each destination. A locked waypoint cycles its own options. Click the deck during Combat to target the span; the terrain inspector shows deck elevation, CF and size limit. | Digital controls for the existing rules |
| Water | Common surface across a body of water, independent bed and physical depth, inspector depth in vertical inches. Rendering alone caps color at 11″. | AS:CE pp. 35, 68–70; digital palette |
| Deferred | BRID construction, optional skidding, VTOL deck landings, naval/submerged movement and bridge-specific fire rules. | AS:CE pp. 64, 83; v7.02 p. 14 |

## Phase 2F.6 optional-rule coverage

| Rule | Coverage | Local authority |
| --- | --- | --- |
| Hull Down | Ground movement reservations for one or more attempts. Confirming spends the actual attempts and logs dice, terrain TN and success. Leaving pays the entry cost. Defense uses TMM 0, half LOS height, +1 against front/side attacks and no partial cover. Vehicles require TUR to shoot. | AS:CE p. 38, v7.02 p. 4 |
| Hitting the Deck | Infantry spend their movement to gain +1 incoming TN, TMM 0 and +1 to their own Anti-Mech attempts. The posture clears when they change position. | AS:CE p. 139, v7.02 p. 23 |
| Digging In | Eligible conventional infantry spend the activation and forgo attacks, spotting and supplemental combat actions. Fieldworks complete in End, provide infantry +2 incoming TN and set TMM to 0. | AS:CE pp. 139, 168, v7.02 pp. 23, 26 |
| Expanded Ground Ranges | Extreme and Horizon direct ground fire uses effective Long damage minus one or halved down. A friendly observer needs sensor contact and geometric LOS. OVL and the Extreme-only C3 exception apply. Uses Standard, MAR and Dual-Factor point budgets. | AS:CE pp. 157, 162–163, v7.02 pp. 12–13 |
| Planted Fields | Clear movement cost, two levels of vegetation, explicit clipped intervening distance, +1 TN per four full inches and LOS blocked at 12 inches. Infantry in fields gain +1 incoming TN. | AS:CE pp. 57–60 and replacement terrain table |
| Extreme Water Depth | Entering or remaining at depth 11 inches or more triggers pressure resolution before Combat. Bridges, airborne units and surface movement avoid the depth check. Uses existing critical and damage handling. | AS:CE p. 135 |
| Minefields toggle | Independent gate for existing BSP minefield purchase and placement. Other Battlefield Support remains available. | AS:CE pp. 54–56, 168–169, v7.02 pp. 11–12 |

All seven are on for new battles by default. The Menu switches apply when a new scenario loads.

### Unresolved and unsupported

- Forced Withdrawal and Morale (pp. 126–127, 169–170, v7.02 pp. 22, 26) need authored home edges, retreat path and off-board scoring decisions. The full-MV instruction needs a hex convention for obstructed routes. See [2H.3](#phase-2h3-tactical-compliance) for the approved tactical routing, checks and outstanding scoring.
- Special Command Abilities (pp. 102–109) require force-level eligibility and commander state. Formation and hidden-unit dependencies conflict with current design exclusions. The independent force-level subset and outstanding dependencies are tracked in [2H.3](#phase-2h3-tactical-compliance).
- Skidding, rapids, bogging and evolving hazards are tracked in [2H.3](#phase-2h3-tactical-compliance).
- Advanced woods/jungle densities, terrain-factor damage and conversion, armed buildings, ENG/TRN construction and alternate mine payloads remain outside the implemented terrain/position paths. Existing BSP mines cover the published BSP profiles. This pass does not use the optional mine-type tables as interchangeable BSP profiles.
- Critical Success/Failure (p. 158), ejection and engine explosions (pp. 161–162), combat drops, VTOL attack passes and remaining alternate payloads remain open. Critical Success/Failure additionally needs a decision for individual MAR rolls and the shared Dual-Factor die.
- Hex LOS stays authoritative. Physical miniature templates and the excluded Concealing Unit Data and Hidden Units systems are outside this pass. The Phase 2G section below covers implemented multi-target presentation. Final compliance remains 2H.

## Phase 2G gameplay UI

| Player action | Control and fixture |
| --- | --- |
| Ground, sprint, jump, altitude and Hold | Movement bar and existing numbered keys. The physical key left of 1 cycles legal destination elevations. Use Mixed HUD review to compare ground, airborne and infantry controls. |
| Charge/DFA, physical, transport and buildings | Existing destination-first physical sequence, Combat Melee (3/V), contextual Load/Unload and normal roof movement. |
| Weapon, alternate ammunition and SPA choices | Attack (1), firing-mode arrows/name, overheat steppers, HT/FLK or Inferno designation, Human TRO and Swordsman choices where eligible. Passive effects flow through the same stat and attack readouts. |
| MAR split-fire | Open the combat special row and select Multi-target. Add two distinct enemies. Edit base allocations, remove a target or choose its row for the individual readout. Tab/Ctrl+Tab and Next Target add legal candidates or cycle the drafted pair. Space, Attack (1) and the amber check confirm the whole declaration. |
| Linked REAR plus forward | Contextual Rear and forward fire action uses the existing linked declaration. Select rear first. Its fixed reservation reduces the forward shot, which retains eligible overheat and point designations. AS:CE pp. 78–79. |
| ECM/ECCM, probe, TAG, Narc, artillery and TAG guidance | Existing contextual inspection/special controls. Use Mixed HUD review and the dedicated electronics and artillery fixtures. |
| BSP and scenarios | Existing setup, aiming and reaction panel. Mixed HUD review starts with BSP setup when enabled. Rule settings apply to the next scenario and detailed logging remains a live preference. |

MAR split fire follows AS:CE p. 175 and v7.02 pp. 26–27. The two roll groups use their own TNs, range budgets and actual results. HT and FLK reservations share the published limits and cannot overlap. For the implemented forward/turret pairing, only one shot may use TUR. Multi-Tasker waives the secondary TN modifier. The separate linked REAR action exposes the existing forward pairing with a fixed rear allocation.

Single-target firing retains alternate ammunition, IF, OV and active SPA choices. [Phase 2H.2](#phase-2h2-reactions-ammunition-and-split-fire) extends split weapon modes and allocation. Configurable spotter selection and REAR with TUR remain open. See the tables above for other rules awaiting mechanics or a design ruling.

## Phase 2H compliance matrix

| Area | Rechecked local authority | Implementation and verification |
| --- | --- | --- |
| Turn sequence, eligibility, simultaneous effects, seeded rolls | AS:CE pp. 30–32, 42–53, 175; errata pp. 2, 8–11, 26–27 | Review declaration/handoff versus End effects in `BattleTurnTests`, `AttackResolutionTests` and `TurnSceneTests`. The combat log uses rolls captured by resolution. Standard, MAR and approved Dual-Factor remain separate settings. |
| Ground movement, infantry, jump and VTOL | pp. 32–38, 68–70; errata pp. 2–4, 15; replacement p. 199 | Compare `GroundUnitTests`, `MovementModeTests`, `InfantryTests` and `VtolTests` for terrain, slope, mode, clearance and facing. AMP tracked/wheeled surface movement now costs four inches per water hex at the water surface elevation. Ordinary vehicles still require a legal terrain or SEAL path. |
| Transport | pp. 38–39, 48–49, 66–67, 77–78, 83–84, 86; errata pp. 4–6, 17 | `TransportTests` and `MixedGroundSceneTests` cover boarding cost, IT/CAR, CT, MT, MEC/XMEC, air drops and losses. Artillery checks disembarked units and carriers, with separate external-rider armor checks. |
| Terrain, structures, LOS and physical combat | pp. 40–48, 56–74; errata pp. 6–10, 13–15; replacement pp. 199–200 | Compare `CombatGeometryTests`, `BuildingTests`, `BridgeTests` and the matching Play Mode fixtures. The accepted hex contact, rear-vertex choice, deck clearance and rooftop collapse rulings remain in effect. Owner-approved interior simplification uses one highest-floor slot per footprint and matches absolute levels for adjacent interior LOS. |
| Weapon and defensive SUAs, damage, criticals and heat | pp. 45–53, 76–91, 175; errata pp. 8–11, 15–19, 26–27 | `WeaponAbilityTests`, `FlakTests`, `BattleDamageTests` and `TacticalReadoutTests` cover listed abilities, attack modes, critical order, effective stats, armor and heat. A delayed artillery launch now counts as weapon fire for heat on the actual launch turn. |
| Electronics and unit artillery | pp. 47–48, 77–91, 151–153; errata pp. 9–10, 15–19, 24; replacement p. 209 | `ElectronicArtilleryTests` and `ArtilleryRangeSceneTests` cover network gates, TAG and artillery. Homing uses the on-board cutoff and arrival-turn TAG. Off-board misses now scatter two inches per point of failure. Unit-artillery rings incorporate elevation. BSP retains its own damage rules. |
| SPA and fitted ammunition | pp. 92–101, 143–150, 175; errata pp. 19–24, 26–27 | Reconcile the 2F.1 and 2F.2 matrices with `PilotAbilityTests`, `WeaponAbilityTests`, `SplitFireSceneTests` and the menu options. Existing custom Dual-Factor designations remain in effect. Unimplemented pairings and reaction windows remain listed below. |
| BSP and optional rules | pp. 38, 54–64, 126–139, 157, 166–170; errata pp. 4, 11–14, 22–26 | `BattlefieldSupportTests`, `EnvironmentTests`, `TacticalHudTests` and the dedicated scenarios cover published support profiles, the approved Air Cover table, weather, terrain effects, posture, extreme depth and expanded range. BSP level immunity and independent scatter rules follow pp. 54–56. |

Open compliance items for the supported roster include some alternate ammo and MAR split combinations, PNT/RAMS and pilot reaction timing, optional SCA/withdrawal/morale, and the advanced terrain and scenario features listed in the earlier matrices. Withdrawal needs an authored retreat edge and a ruling for obstructed full-MV routes. The owner approved the building-interior adaptation during 2H. Adjacent occupied hexes across a shared boundary have direct interior LOS only at identical absolute floor levels. On uneven lots, the eligible entry hexes lie at the highest absolute interior floor. See the [manual acceptance checklist](Testing.md#phase-2h-manual-acceptance).

## Phase 2H.1 tactical follow-up

| Action | Implementation and eligibility | Authority |
| --- | --- | --- |
| Paved-route bonus | Tracked and wheeled vehicles get +2 inches of allowance only when their complete route stays on authored pavement and intact bridge decks. The road-only budget travels with waypoints and undo. Any off-road step requires the normal budget. Decorative roads retain their authored terrain. | AS:CE pp. 34–35; replacement p. 199, footnote 2 |
| Deliberate overheating | Any eligible surviving ’Mech can choose +1 heat once in the final End step, after normal cooling and external heat. Uses the normal heat and shutdown readouts. The phase button advances when the player has finished making choices. | AS:CE pp. 52–53; v7.02 pp. 10–11 |
| Active STL | Eligible non-infantry may toggle STL once per End. Weapon defense and own emissions change together. Standard ECM cannot project while STL is on. Angel retains one ECCM field. BA keeps its passive range modifier without an End toggle. | AS:CE pp. 77, 79–80, 161; replacement p. 200 |
| UMU | Starts a separate Swim activation in water. Spend two inches per horizontal hex or vertical level. Depth uses the selected reachable elevation between surface and bed. SUBS/SUBW adjust swimming TMM. The owner approved separate dry and swim activations with a shoreline stop at the transition. | AS:CE pp. 35–36, 43, 79–80; replacement pp. 199–200, 207; owner ruling |

Paved-route bonuses, deliberate overheating and the STL control are enabled in default battle setup and can be toggled independently. UMU is equipment-driven. Native naval units, WiGE and legacy miniature-only free positioning are outside the current fixture scope.

## Phase 2H.2 reactions, ammunition and split fire

| Rule | Verified source | Implemented coverage |
| --- | --- | --- |
| PNT against weapon fire | AS:CE pp. 76, 87–88 and v7.02 p. 18 | Default-on Point defense switch. Before dice, spend from the target's per-turn rating against a launcher with IF, SRM or LRM. One applies the AMS damage rule, two cancel. The rating resets each turn and the defense has no firing-arc gate. Declared OV still generates heat on interception. |
| Arrow IV defense | AS:CE pp. 87–88, 151–152 and v7.02 p. 18 | The explicitly targeted unit can react, including a TAG-designated homing target on the arrival turn. Area-aimed shots allow no reaction by incidental targets, per owner ruling. One point adds +1 TN and halves damage down. Two cancel. Zero-damage missile payloads are intercepted by one point. |
| RAMS | AS:CE pp. 76, 88–89 | First use locks self or nearby friendly defense for the turn. Own defense uses the AMS arc rules including mounted turret coverage. Escort defense within two inches removes one damage. The defender chooses after seeing successful dice. |
| Lucky and Float Like a Butterfly | AS:CE pp. 96–97, v7.02 p. 27 | Scenario charges on staged ordinary weapon and physical attack rolls. Float also covers a queued critical effect roll. Attacker gets first choice on mixed point rolls, then defender on pass. One whole-attack reroll, including a fresh shared pilot die in Dual-Factor. Rerolls stand and logs retain original and replacement dice. |
| Weapon Specialist | AS:CE p. 101, v7.02 p. 27 | Standard direct fire can deal half damage on a one-point miss. MAR and approved Dual-Factor offer one failed point reroll per turn. Dual-Factor retains the shared pilot die. |
| Inferno, magnetic pulse and paired rounds | AS:CE pp. 145, 148–149 and v7.02 pp. 23–24, 27 | Inferno conversion comes from normal damage. Magnetic pulse suppresses damage from designated points. FLK, HT and ammunition reservations remain exclusive. Paired allocation uses a two-point rating reservation and prohibits the lone-point exception on a split declaration. |
| Tracer and artillery illumination | AS:CE pp. 62, 144–145 and replacement alternate munitions table | Tracer removes the one-point dusk/dawn penalty or reduces deeper darkness by one, on full or AC-only attacks. Illumination uses ordinary artillery impact and scatter, three- or four-hex coverage and expiry at the tenth End Phase. No damage. |
| MAR split, Standard Multi-Tasker and Ground-Hugger | AS:CE pp. 95, 98, 175 and v7.02 pp. 26–27 | Primary/secondary base budgets use their own ranges with shared HT/FLK and supported ammunition reservations. Direct, TUR, IF and eligible special-weapon profiles are selectable. Only one TUR attack and distinct IF spotters. Eligible OV shares the attacker's printed capacity. Multi-Tasker and VTOL Ground-Hugger waive the MAR secondary +1. Standard Multi-Tasker can commit two direct half-damage attacks together, including both against one unit. Dual-Factor keeps the approved single-target scope. |

Open items include Combat Intuition, Street Fighter, Tactical Genius, Lucky on control rolls and reroll prompts for ancillary artillery/BSP/TAG/Narc rolls. Standard Multi-Tasker still requires both targets up front. Manual spotter selection and REAR plus TUR remain open. Unimplemented ammunition includes artillery Smoke, Inferno IV and Thunder variants, missile Smoke, Anti-TSM, mine-clearance and deployment. Commander designation is required before Tactical Genius can be offered. Skidding, aerospace missiles, and other advanced optional rules remain outside this follow-up.

### Swarm and Swarm-I

| Method | First target | Retargeting |
| --- | --- | --- |
| Standard | Resolve the selected full weapon or LRM attack on one 2D6 roll. | After an eligible miss, randomly try each legal alternate once. Stop at the first hit and use the LRM rating at that target's range. |
| MAR | Keep ordinary hits and successful ammunition points on the declared target. LRM rating limits Swarm designations and shares its reservation across split shots. | The owner approved a separate search for each missed Swarm-designated point, even in a mixed result. Roll fresh 2D6 for each alternate. A hit delivers at most that point before defenses. |
| Dual-Factor | The same allocation and mixed-result convention as MAR. | Keep the original accepted shared pilot die. Roll one new point die per alternate. |

AS:CE p. 150 and the seventh-printing alternate-munitions table govern eligibility and conventional retargeting. v7.02 pp. 26–27 govern point allocation and grouped damage. The hex adapter uses a two-inch radius centered on the original target, so alternates are on its hex or adjacent hexes. Eligible alternates satisfy normal LRM range, LOS and arc checks. Normal Swarm may hit friendlies. Swarm-I excludes friendlies. A point stops after a hit, cover impact, or interception. Group successful redirects per parent shot and alternate target for damage, defenses and critical checks. Each follow-up uses the existing PNT and RAMS timing. Alternate attempts do not start new activations or whole-attack reroll windows.

The detailed panel separates primary damage from the conditional chance of an alternate hit on an eligible miss. It reports the legal alternate count and friendly count. Ordinary reaction choices are excluded from these probabilities. The detailed log records selection dice, target, TN, roll, cover and interception against the actual candidate. The ammunition test scenario includes both loads.

## Phase 2H.3 tactical compliance

| System | Local authority | Coverage |
| --- | --- | --- |
| Vegetation and additional surfaces | AS:CE pp. 56–61, 135–137, v7.02 p. 22, replacement pp. 202, 207 | Explicit Light/Heavy/Ultra-Heavy woods and jungle use the replacement costs and access restrictions. Legacy woods retain accepted behavior. Advanced vegetation shares the approved fractional LOS threshold and largest applicable modifier. Mud, deep snow, swamp, quicksand, tundra, sand, gravel, rails for non-rail movement, and ultra-rough use enabled terrain profiles. |
| Interrupted routes | AS:CE pp. 58–60, 74–75, 135–136, v7.02 pp. 14–15 | Ground bog checks, jump escape, swamp-to-quicksand, sinking, thin ice, magma crust and liquid magma, skid triggers, collision and abrasion, and current drift. Interruption rewrites the authoritative route and discards its unused portion. Terrain changes update the hex and inspector. |
| Terrain engineering and conversion | AS:CE pp. 91, 166–167, 169, 173; v7.02 p. 26 and replacement Terrain Factor and Conversion Table | TRN builds Fieldworks using the Dig In action. SAW/ENG spends its attack on three automatic woods TF damage. Fire reduces vegetation TF, and conversion updates the terrain. |
| Forced withdrawal | AS:CE pp. 126–127, v7.02 p. 22 | Assign home edges. The prototype fixtures use the low-row Allied and high-row enemy edges. Crippled units keep their attacks and route to an appropriate edge through the existing pathfinder. Finish the furthest affordable stop on the selected legal ground route, or choose a legal advancing landing for jump/flight. Allow arbitrary final facing. Remove the unit and passengers alive at exit. Fast Withdrawal exposes voluntary exit at legal edges. |
| Morale | AS:CE pp. 169–170, v7.02 p. 26, replacement p. 210 | End-phase damaging Inferno/cruise, crippling damage and infantry threshold triggers. Exemptions, Iron Will, commander/LOS recovery factors, and the approved single-roll cause combination. Routed units keep eligible attacks, lose spotting and must retreat. Recovery does not clear independent crippling damage. |
| Command abilities | AS:CE pp. 29, 102–108, v7.02 pp. 20–21 | Authored command and deputies, skill-based allocation limits, commander loss, Berserkers, Esprit de Corps, Anti-Mech Training, Highlander Burial, Siege, Infantry Dragoons, Fast Withdrawal, Combined Arms, Small Unit Actions, Regional Specialization and Tactical Adjustments. Tactical Genius (p. 100) uses an explicit losing-commander reroll prompt and two-turn spacing. |

The owner approved routing through a legal detour and using as much of the selected allowance as the route permits. Skidding stops at the last legal hex if collision or the map edge prevents another step. Hazard checks occur at the hex where the relevant segment resolves. A blocked rapid drift holds the last occupied hex. A two-inch hazard footprint uses the containing hex. Per-turn morale combines each distinct ordnance modifier once and applies the infantry BattleMech-attacker modifier when a BattleMech contributes qualifying damage.

Deliberate weapon targeting of terrain awaits the owner’s ruling on the direct-fire TN convention. AS:CE p. 173 defines a 2-inch conversion area, damage to Terrain Factor, the order for clearing layers, and a possible accidental fire (pp. 166–167). AS:CE v7.02 p. 26 replaces the terrain table. These sources give no explicit direct-fire TN for that area. AS:CE p. 73 uses the immobile-target convention for buildings. Applying that convention to a terrain aim point would be a project ruling. The existing SAW/ENG automatic damage and fire-driven conversion already have explicit resolution rules. MAR’s area-effect exception is on AS:CE p. 175 as replaced by v7.02. The direct-fire ruling also needs to settle how modifiers and Dual-Factor apply to the declared area before exposing it as a player action.

Remaining limitations include full scenario scoring and captured crews, formation-based, off-map, deployment and hidden-unit SCAs, unimplemented specialization variants, initiative banking, destructive weather, heavy-industrial hazards, rail vehicles, armed buildings, and firefighting. The existing ammunition and SPA exclusions remain except where this section supersedes them. No Phase 3 or campaign changes.

## Phase 4D AI coverage

AI uses the existing gameplay implementations. The thresholds and candidate limits are AI policy.

| Ability / action | Local authority | AI coverage |
| --- | --- | --- |
| IF, TAG/LTAG, Narc and semi-guided missiles | AS:CE pp. 41, 77–90, 150. v7.02 TAG replacement p. 19 and semi-guided replacement p. 24 | Eligible spotters and designation; compatible missile fire and separate Narc launch value. |
| ART and Arrow IV | AS:CE pp. 47, 48, 151–153 and 209. v7.02 pp. 22–24 | Point and direct previews, area/scatter and friendly-fire risk, fitted ammunition, delayed rounds and arrival-turn guidance. Illumination remains player-directed. |
| ECM/AECM/ECCM, probe, C3 and STL | AS:CE pp. 76–79, 161–163. v7.02 ECM/AECM revisions and replacement attack table p. 200 | Projected coverage/contact, active mode selection, actual targeting modifiers and STL. The information-only Probe scan remains manual. |
| IT/CT/CAR, MT, MEC/XMEC and OMNI | AS:CE pp. 38–39, 48–49, 78, 86. v7.02 pp. 4–6 | Passengers use legal boarding/dismount windows, including internal lift and compatible external BA. Mech bay rules remain available, with no dedicated mech airlift AI. |
| Charge, DFA, Standard, MEL and AM | AS:CE pp. 45–46, 68, 76–79. v7.02 pp. 8–9, 15 | Contact paths, firing arc, movement reservation, target value and expected self-damage. Ground Charge and Jump DFA are distinct candidates. |
| AC/LRM/SRM, REAR/TUR, HT, FLK, TOR and alternate ammunition | AS:CE pp. 76–91, 143–150, 175. v7.02 pp. 22–27, including point-designation corrections | Legal firing profiles and point options. Standard, MAR and Dual-Factor use existing preview and resolution rules. Swarm estimates hostile and friendly retargeting separately. |
| Passive equipment and protections | AS:CE pp. 76–91 and replacement tables | Included where exposed by movement, stat, attack and damage previews. |

Building attacks, support purchase/use, reaction spending, digging in, sensor scan UI, deliberate overheating and manual split-fire remain player-directed. The AI forecasts foreseeable blast exposure and damage using current visible units. It does not predict future locations, transport destruction or critical effect chains. Formation and multi-unit tactical planning stay in Phase 4E.

## Phase 4E.1 mission actions

| Action | Timing and authority |
| --- | --- |
| Scan | Combat declaration, next End resolution, eligible scanner and target, probe/ECM and attack restrictions from Draconis Reach pp. 167–168. |
| Extract | Movement, after locking a legal edge destination with 2″ left; records mission departure separately. Pushback use is limited to turns 6–8. |
| Cargo Load/Unload | Legal Movement destination, SZ/CT capacity and −2″ ground MV per Draconis Reach p. 171. Cargo falls onto the battlefield on carrier destruction. |
| Capture | Asset Capture variant only. Dismounted infantry or BA captures an adjacent crippled unit within one elevation level. |
| Commander and reserves | Track setup and mission entry timing. The original commander's destruction incurs −2 initiative. |

Objective scoring remains independent of AI. See [Mission Framework](Mission_Framework.md) for template coverage, adaptations and deferred rules.
