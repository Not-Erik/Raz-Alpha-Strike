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
        public readonly int Skill, Attacker, Target, Woods, Cover, Water, EnvironmentModifier;
        public readonly bool SwordsmanCritical, SwordsmanAvailable;
        public readonly int PilotDamage;
        public double DamageChance => Hits / 36.0 * (MinimumDamageOnHit > 0 ? 1 : TargetDamage > 0 ? 0.5 : 0);
        public int Hits => CombatGeometry.SuccessfulRolls(Number);

        internal PhysicalAttackPreview(PhysicalAttackIntent kind, Hex destination, HexDirection facing,
            int cost, int skill, int attacker, int target, int woods, int cover, int water,
            int damage, int selfOnHit, int selfOnMiss, int targetWaterDepth, int attackerWaterDepth, bool minimalDamage = false,
            int heatOnHit = 0, int? minimum = null, bool swordsmanCritical = false, bool swordsmanAvailable = false, int pilotDamage = 0,
            int environment = 0)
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
            Water = water;
            EnvironmentModifier = environment;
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
        }
    }

    internal static class PhysicalCombat
    {
        internal static bool TryPreview(BattlefieldMap map, UnitState attacker, UnitState target,
            PhysicalAttackIntent kind, Hex from, HexDirection facing, int cost, out PhysicalAttackPreview preview,
            bool swordsmanCritical = false)
        {
            preview = default;
            var profile = attacker?.Definition.Profile;
            bool antiMech = kind == PhysicalAttackIntent.AntiMech;
            if (profile == null || target?.Definition.Profile == null || attacker.Team == target.Team ||
                target.IsDestroyed || target.Carrier != null || !attacker.CanAttack || map.Environment?.CanAttack(attacker) == false ||
                !profile.AllowsPhysical(kind) || attacker.Movement == MovementMode.Sprint ||
                attacker.Airborne || attacker.UsedVtolMovement || ((kind == PhysicalAttackIntent.Dfa || antiMech) && target.Airborne) ||
                (kind == PhysicalAttackIntent.Dfa && attacker.JumpMove < 2) || !map.Contains(from) || !map.Contains(target.Position) ||
                from.Distance(target.Position) != 1 || profile.HasFacing && !CombatGeometry.InArc(from, facing, target.Position))
                return false;

            var targetProfile = target.Definition.Profile;
            int height = Math.Abs(GroundMovement.Level(map[from], profile) -
                target.LevelOn(map[target.Position]));
            // Use the hex contact limit for all supported physical attacks.
            if (height > 1) return false;
            var sight = CombatGeometry.Trace(map, from, target.Position, attackerProfile: profile, targetProfile: targetProfile, targetAltitude: target.Altitude);
            if (sight.BlockedBy != null) return false;

            bool dfa = kind == PhysicalAttackIntent.Dfa;
            bool special = dfa || kind == PhysicalAttackIntent.Charge;
            int movement = special ? (dfa ? 2 : 0) : CombatGeometry.AttackerMovementModifier(attacker);
            bool industrialTsm = profile.HasAbility("I-TSM");
            // Physical attacks retain their own movement and DFA modifiers. Jumping Jack is for weapons.
            if (!special && attacker.Movement == MovementMode.Jump && attacker.HasSpa(PilotAbility.JumpingJack)) movement = 2;
            int attackerModifier = profile.FireControlPenalty + movement + (special || antiMech ? 1 : 0) +
                (antiMech && profile.Kind == UnitKind.ConventionalInfantry ? 3 : 0) + (industrialTsm ? 2 : 0) -
                (attacker.HasSpa(PilotAbility.MeleeSpecialist) ? 1 : 0);
            int targetModifier = CombatGeometry.TargetModifier(target) + (target.ExternalPassenger != null ? 3 : 0) +
                (target.HasSpa(PilotAbility.Dodge) ? 2 : 0);
            int size = profile.Size, halfTmm = (dfa ? attacker.JumpTmm : attacker.GroundTmm) / 2;
            int jumpJets = profile.JumpTmmAdjustment;
            int damage = size + (special ? halfTmm : 0) + (dfa ? 1 + (Math.Abs(jumpJets) >= 2 ? Math.Sign(jumpJets) : 0) :
                kind == PhysicalAttackIntent.Mel ? 1 : 0);
            var shortDamage = antiMech ? attacker.WeaponDamage(WeaponRange.Short) : default;
            int heat = antiMech && !targetProfile.HasAbility("FR") ? attacker.AbilityDamage("HT", WeaponRange.Short).Points : 0;
            if (antiMech)
            {
                if (shortDamage.Points == 0 && !shortDamage.Minimal && heat == 0) return false;
                damage = shortDamage.Minimal ? 1 : shortDamage.Points;
                if (!target.TracksHeat) { damage += heat; heat = 0; }
            }
            if ((kind is PhysicalAttackIntent.Standard or PhysicalAttackIntent.Mel) &&
                (industrialTsm || profile.HasAbility("TSM") && attacker.Readout.Heat != HeatStage.Cool)) damage++;
            bool swordsman = kind == PhysicalAttackIntent.Mel && attacker.HasSpa(PilotAbility.Swordsman);
            if (swordsmanCritical && !swordsman) return false;
            int pilotDamage = attacker.HasSpa(PilotAbility.MeleeMaster) ? (size + 1) / 2 : 0;
            if (kind is PhysicalAttackIntent.Standard or PhysicalAttackIntent.Mel)
            {
                if (attacker.HasSpa(PilotAbility.FistFire)) pilotDamage += (attacker.WeaponDamage(WeaponRange.Short).Points + 1) / 2;
                if (attacker.HasSpa(PilotAbility.Zweihander)) pilotDamage++;
            }
            if (swordsman && !swordsmanCritical) pilotDamage++;
            damage += pilotDamage;
            damage += CombatGeometry.RearBonus(target, from);
            if (target.HasArmorAbility("RFA") && heat > 0) heat = Math.Max(1, heat / 2);
            int minimum = WeaponDefense.Physical(target, damage - (shortDamage.Minimal ? 1 : 0));
            damage = WeaponDefense.Physical(target, damage);
            int selfHit = dfa ? size : special ? halfTmm + (target.Definition.Profile.Size >= 3 ? 1 : 0) : 0;
            preview = new PhysicalAttackPreview(kind, from, facing, cost, profile.Skill, attackerModifier, targetModifier,
                sight.Woods ? 1 : 0, sight.Cover ? 1 : 0, sight.Underwater ? 1 : 0, damage,
                dfa ? WeaponDefense.Physical(attacker, selfHit, selfDfa: true) : selfHit,
                dfa ? WeaponDefense.Physical(attacker, size + 1, selfDfa: true) : 0,
                target.Airborne ? 0 : WaterState(map[target.Position], targetProfile), WaterState(map[from], profile),
                shortDamage.Minimal, heat, minimum, swordsmanCritical, swordsman, pilotDamage,
                sight.Smoke + (map.Environment?.AttackModifier(map, attacker, from, target.Position, weapon: false) ?? 0));
            return true;
        }

        private static int WaterState(Tile tile, UnitProfile profile)
        {
            int depth = GroundMovement.WaterDepth(tile, profile);
            return depth == 0 ? 0 : depth >= profile.Height ? 2 : 1;
        }
    }
}
