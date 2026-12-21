using System;

namespace AlphaStrike.Battlefield
{
    public readonly struct PhysicalAttackPreview
    {
        public readonly PhysicalAttackIntent Kind;
        public readonly Hex Destination;
        public readonly HexDirection Facing;
        public readonly int Cost, Number, TargetDamage, SelfOnHit, SelfOnMiss;
        public readonly int TargetWaterDepth, AttackerWaterDepth;
        public readonly bool MinimalDamage;
        public readonly int HeatOnHit;
        public readonly int MinimumDamageOnHit;
        public readonly int Skill, Attacker, Target, Woods, Cover, Water, EnvironmentModifier, Fields;
        public readonly bool SwordsmanCritical, SwordsmanAvailable;
        public readonly int PilotDamage;
        public readonly int BerserkModifier, HighlanderModifier, AntiMechTrainingModifier;
        internal readonly PhysicalAttackFactors Audit;
        public double DamageChance => Hits / 36.0 * (MinimumDamageOnHit > 0 ? 1 : TargetDamage > 0 ? 0.5 : 0);
        public int Hits => CombatGeometry.SuccessfulRolls(Number);

        internal PhysicalAttackPreview(PhysicalAttackIntent kind, Hex destination, HexDirection facing,
            int cost, int skill, int attacker, int target, int woods, int cover, int water,
            int damage, int selfOnHit, int selfOnMiss, int targetWaterDepth, int attackerWaterDepth, bool minimalDamage = false,
            int heatOnHit = 0, int? minimum = null, bool swordsmanCritical = false, bool swordsmanAvailable = false, int pilotDamage = 0,
            int environment = 0, PhysicalAttackFactors audit = default, int fields = 0,
            int berserk = 0, int highlander = 0, int antiMechTraining = 0)
        {
            Kind = kind;
            Destination = destination;
            Facing = facing;
            Cost = cost;
            Skill = skill;
            Attacker = attacker;
            Target = target;
            Woods = woods;
            Cover = cover;
            Fields = fields;
            Water = water;
            EnvironmentModifier = environment;
            Audit = audit;
            Number = skill + attacker + target + woods + cover + water + environment;
            TargetDamage = damage;
            SelfOnHit = selfOnHit;
            SelfOnMiss = selfOnMiss;
            TargetWaterDepth = targetWaterDepth;
            AttackerWaterDepth = attackerWaterDepth;
            MinimalDamage = minimalDamage;
            HeatOnHit = heatOnHit;
            MinimumDamageOnHit = minimum ?? damage - (minimalDamage ? 1 : 0);
            SwordsmanCritical = swordsmanCritical;
            SwordsmanAvailable = swordsmanAvailable;
            PilotDamage = pilotDamage;
            BerserkModifier = berserk;
            HighlanderModifier = highlander;
            AntiMechTrainingModifier = antiMechTraining;
        }
    }

    internal static class PhysicalCombat
    {
        internal static bool TryPreview(BattlefieldMap map, UnitState attacker, UnitState target,
            PhysicalAttackIntent kind, Hex from, HexDirection facing, int cost, out PhysicalAttackPreview preview,
            bool swordsmanCritical = false, int? approachLevel = null)
        {
            preview = default;
            var profile = attacker?.Definition.Profile;
            bool antiMech = kind == PhysicalAttackIntent.AntiMech;
            if (profile == null || target?.Definition.Profile == null || attacker.Team == target.Team ||
                target.IsDestroyed || target.Carrier != null || !attacker.CanAttack || attacker.DiggingIn || map.Environment?.CanAttack(attacker) == false ||
                !profile.AllowsPhysical(kind) || attacker.Movement == MovementMode.Sprint ||
                attacker.Airborne || attacker.UsedVtolMovement || (attacker.HullDown && profile.IsVehicle) || ((kind == PhysicalAttackIntent.Dfa || antiMech) && target.Airborne) ||
                (kind == PhysicalAttackIntent.Dfa && attacker.JumpMove < 2) || !map.Contains(from) || !map.Contains(target.Position) ||
                from.Distance(target.Position) != 1 || profile.HasFacing && !CombatGeometry.InArc(from, facing, target.Position))
                return false;

            var targetProfile = target.Definition.Profile;
            var structure = map.BuildingAt(target.Position);
            if (target.BuildingPosition == BuildingPosition.Interior && targetProfile.IsInfantry && structure is { Collapsed: false } &&
                !(profile.IsInfantry && attacker.BuildingPosition == BuildingPosition.Interior && map.BuildingAt(from) == structure)) return false;
            int height = Math.Abs((approachLevel ?? (from.Equals(attacker.Position) ? attacker.LevelOn(map[from]) : GroundMovement.Level(map[from], profile))) -
                target.LevelOn(map[target.Position]));
            // Use the hex contact limit for all supported physical attacks.
            if (height > 1) return false;
            var sight = CombatGeometry.Trace(map, from, target.Position, attackerProfile: profile, targetProfile: targetProfile,
                attackerAltitude: approachLevel ?? (from.Equals(attacker.Position) ? CombatGeometry.SightAltitude(map, attacker) : null),
                targetAltitude: CombatGeometry.SightAltitude(map, target),
                attackerHullDown: attacker.HullDown, targetHullDown: target.HullDown);
            if (sight.BlockedBy != null) return false;

            bool dfa = kind == PhysicalAttackIntent.Dfa;
            bool special = dfa || kind == PhysicalAttackIntent.Charge;
            int movement = special ? (dfa ? 2 : 0) : CombatGeometry.AttackerMovementModifier(attacker);
            bool industrialTsm = profile.HasAbility("I-TSM");
            // Physical attacks retain their own movement and DFA modifiers. Jumping Jack is for weapons.
            if (!special && attacker.Movement == MovementMode.Jump && attacker.HasSpa(PilotAbility.JumpingJack)) movement = 2;
            int specialTn = special || antiMech ? 1 : 0, infantryTn = antiMech && profile.Kind == UnitKind.ConventionalInfantry ? 3 : 0;
            int deckTn = antiMech && attacker.HitTheDeck ? 1 : 0;
            int industrialTn = industrialTsm ? 2 : 0, specialist = attacker.HasSpa(PilotAbility.MeleeSpecialist) ? -1 : 0;
            int berserk = attacker.Berserk ? -1 : 0;
            int highlander = dfa && attacker.HasCommand(CommandAbility.HighlanderBurial) ? -1 : 0;
            int training = antiMech && attacker.HasCommand(CommandAbility.AntiMechTraining) ? -1 : 0;
            int attackerModifier = profile.FireControlPenalty + movement + specialTn + infantryTn + deckTn + industrialTn + specialist + berserk + highlander + training;
            var targetFactors = CombatGeometry.ReadTargetFactors(target, CombatGeometry.RearBonus(target, from) > 0);
            int mechanized = target.ExternalPassenger != null ? 3 : 0, dodge = target.HasSpa(PilotAbility.Dodge) ? 2 : 0;
            int targetModifier = targetFactors.Total + mechanized + dodge;
            int size = profile.Size, halfTmm = (dfa ? attacker.JumpTmm : attacker.GroundTmm) / 2;
            int jumpJets = profile.JumpTmmAdjustment;
            int jetsDamage = dfa && Math.Abs(jumpJets) >= 2 ? Math.Sign(jumpJets) : 0;
            int kindDamage = (dfa || kind == PhysicalAttackIntent.Mel ? 1 : 0) - highlander;
            var shortDamage = antiMech ? attacker.ModifyHullDownDamage(attacker.PhysicalWeaponReference(WeaponRange.Short)) : default;
            int heat = antiMech && !targetProfile.HasAbility("FR") ? attacker.AbilityDamage("HT", WeaponRange.Short).Points : 0;
            if (antiMech && !shortDamage.Present && heat == 0) return false;
            int baseDamage = antiMech ? shortDamage.Minimal ? 1 : shortDamage.Points :
                attacker.HullDown && profile.IsMech ? Math.Max(1, size - 1) : size;
            bool minimalDamage = shortDamage.Minimal || !antiMech && attacker.HullDown && profile.IsMech && size == 1;
            int heatDamage = antiMech && !target.TracksHeat ? heat : 0;
            heat -= heatDamage;
            int tsmDamage = (kind is PhysicalAttackIntent.Standard or PhysicalAttackIntent.Mel) &&
                (industrialTsm || profile.HasAbility("TSM") && attacker.Readout.Heat != HeatStage.Cool) ? 1 : 0;
            bool swordsman = kind == PhysicalAttackIntent.Mel && attacker.HasSpa(PilotAbility.Swordsman);
            if (swordsmanCritical && !swordsman) return false;
            int master = attacker.HasSpa(PilotAbility.MeleeMaster) ? (size + 1) / 2 : 0;
            bool melee = kind is PhysicalAttackIntent.Standard or PhysicalAttackIntent.Mel;
            int fist = melee && attacker.HasSpa(PilotAbility.FistFire) ? (attacker.PhysicalWeaponReference(WeaponRange.Short).Points + 1) / 2 : 0;
            int zwei = melee && attacker.HasSpa(PilotAbility.Zweihander) ? 1 : 0;
            int sword = swordsman && !swordsmanCritical ? 1 : 0;
            int pilotDamage = master + fist + zwei + sword, rear = CombatGeometry.RearBonus(target, from);
            int damage = baseDamage + (special ? halfTmm : 0) + kindDamage + jetsDamage + heatDamage + tsmDamage + pilotDamage + rear;
            int rawHeat = heat;
            if (target.HasArmorAbility("RFA") && heat > 0) heat = Math.Max(1, heat / 2);
            int minimum = WeaponDefense.Physical(target, damage - (minimalDamage ? 1 : 0), out var minimumSteps);
            damage = WeaponDefense.Physical(target, damage, out var maximumSteps);
            int selfHit = dfa ? size : special ? halfTmm + (target.Definition.Profile.Size >= 3 ? 1 : 0) : 0;
            int selfMiss = dfa ? size + 1 : 0;
            var hitSteps = new PhysicalDefenseSteps(selfHit, selfHit, selfHit, selfHit);
            var missSteps = default(PhysicalDefenseSteps);
            int defendedSelfHit = dfa ? WeaponDefense.Physical(attacker, selfHit, out hitSteps, selfDfa: true) : selfHit;
            int defendedSelfMiss = dfa ? WeaponDefense.Physical(attacker, selfMiss, out missSteps, selfDfa: true) : 0;
            var environmental = map.Environment?.AttackModifiers(map, attacker, from, target.Position, weapon: false) ?? default;
            preview = new PhysicalAttackPreview(kind, from, facing, cost, profile.Skill, attackerModifier, targetModifier,
                sight.VegetationModifier + sight.Fields, sight.Cover ? 1 : 0, sight.Underwater ? 1 : 0, damage,
                defendedSelfHit, defendedSelfMiss,
                target.Airborne || target.OnBridgeDeck ? 0 : WaterState(map[target.Position], targetProfile),
                attacker.OnBridgeDeck && from.Equals(attacker.Position) ? 0 : WaterState(map[from], profile),
                minimalDamage, heat, minimum, swordsmanCritical, swordsman, pilotDamage,
                sight.Smoke + environmental.Total,
                new PhysicalAttackFactors((movement, profile.FireControlPenalty, specialTn, infantryTn, industrialTn, specialist, mechanized, dodge, deckTn),
                    (baseDamage, special ? halfTmm : 0, kindDamage, jetsDamage, heatDamage, tsmDamage, rear, master, fist, zwei, sword),
                    (selfHit, selfMiss, rawHeat), targetFactors, environmental, sight.Smoke,
                    (maximumSteps, minimumSteps, hitSteps, missSteps)), fields: sight.Fields, berserk: berserk, highlander: highlander, antiMechTraining: training);
            return true;
        }

        private static int WaterState(Tile tile, UnitProfile profile)
        {
            int depth = GroundMovement.WaterDepth(tile, profile);
            return depth == 0 ? 0 : depth >= profile.Height ? 2 : 1;
        }
    }
}
