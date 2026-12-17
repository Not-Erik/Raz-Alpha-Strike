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
        public int Hits => CombatGeometry.SuccessfulRolls(Number);

        internal PhysicalAttackPreview(PhysicalAttackIntent kind, Hex destination, HexDirection facing,
            int cost, int number, int damage, int selfOnHit, int selfOnMiss, int targetWaterDepth, int attackerWaterDepth)
        {
            Kind = kind;
            Destination = destination;
            Facing = facing;
            Cost = cost;
            Number = number;
            TargetDamage = damage;
            SelfOnHit = selfOnHit;
            SelfOnMiss = selfOnMiss;
            TargetWaterDepth = targetWaterDepth;
            AttackerWaterDepth = attackerWaterDepth;
        }
    }

    internal static class PhysicalCombat
    {
        internal static bool TryPreview(BattlefieldMap map, UnitState attacker, UnitState target,
            PhysicalAttackIntent kind, Hex from, HexDirection facing, int cost, out PhysicalAttackPreview preview)
        {
            preview = default;
            var profile = attacker?.Definition.Profile;
            if (profile == null || target?.Definition.Profile == null || attacker.Team == target.Team ||
                target.IsDestroyed || !attacker.CanAttack || !profile.AllowsPhysical(kind) || attacker.Movement == MovementMode.Sprint ||
                attacker.Airborne || attacker.UsedVtolMovement || (kind == PhysicalAttackIntent.Dfa && target.Airborne) ||
                (kind == PhysicalAttackIntent.Dfa && attacker.JumpMove < 2) || !map.Contains(from) || !map.Contains(target.Position) ||
                from.Distance(target.Position) != 1 || !CombatGeometry.InArc(from, facing, target.Position))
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
            int movement = special ? (dfa ? 2 : 0) :
                attacker.Movement == MovementMode.Jump ? 2 : attacker.Movement == MovementMode.Standstill || !attacker.CanMove ? -1 : 0;
            int number = profile.Skill + profile.FireControlPenalty + movement + CombatGeometry.TargetModifier(target) +
                (special ? 1 : 0) + (sight.Woods ? 1 : 0) + (sight.Cover ? 1 : 0) + (sight.Underwater ? 1 : 0);
            int size = profile.Size, halfTmm = (dfa ? attacker.JumpTmm : attacker.GroundTmm) / 2;
            int jumpJets = profile.JumpTmmAdjustment;
            int damage = size + (special ? halfTmm : 0) + (dfa ? 1 + (Math.Abs(jumpJets) >= 2 ? Math.Sign(jumpJets) : 0) :
                kind == PhysicalAttackIntent.Mel ? 1 : 0);
            damage += CombatGeometry.RearBonus(target, from);
            int selfHit = dfa ? size : special ? halfTmm + (target.Definition.Profile.Size >= 3 ? 1 : 0) : 0;
            preview = new PhysicalAttackPreview(kind, from, facing, cost, number, damage, selfHit, dfa ? size + 1 : 0,
                target.Airborne ? 0 : WaterState(map[target.Position], targetProfile), WaterState(map[from], profile));
            return true;
        }

        private static int WaterState(Tile tile, UnitProfile profile)
        {
            int depth = GroundMovement.WaterDepth(tile, profile);
            return depth == 0 ? 0 : depth >= profile.Height ? 2 : 1;
        }
    }
}
