using System;

namespace AlphaStrike.Battlefield
{
    public enum CampaignEdgeWindow
    {
        AttackAfterDice, MotiveAfterDice, CriticalAfterDice, WeaponBeforeDice, Spotting,
        CombatStart, FriendlyDamage, EndPhase, PhysicalDamage, PhysicalAfterDice, Movement
    }

    public struct CampaignEdgeFacts
    {
        public CampaignEdgeWindow Window;
        public bool RearTarget, Jumped, ShortRange, Hit, Standstill, FriendlySmaller,
            Ground, Sprint, WeaponAttack;
        public int OriginalRoll, DistanceHexes, Heat, IncomingDamage, SprintedTmm, Requested;
    }

    public readonly struct CampaignEdgeEffect
    {
        public readonly int Tokens, AttackBonus, ExtraDamage, HeatReduction, Prevention, MoveInches, Tmm, JumpPenaltyReduction;
        public readonly bool Reroll, RerollWholeAttack, NewCritical, MayAttackWhileSpotting, ChangeFacing, CrossEnemyHexes;
        internal CampaignEdgeEffect(int tokens, int attack = 0, int damage = 0, int heat = 0, int prevention = 0,
            int move = 0, int tmm = 0, int jumpPenalty = 0, bool reroll = false, bool critical = false,
            bool spot = false, bool face = false, bool cross = false, bool whole = false) =>
            (Tokens, AttackBonus, ExtraDamage, HeatReduction, Prevention, MoveInches, Tmm, JumpPenaltyReduction,
                Reroll, RerollWholeAttack, NewCritical, MayAttackWhileSpotting, ChangeFacing, CrossEnemyHexes) =
                (tokens, attack, damage, heat, prevention, move, tmm, jumpPenalty, reroll, whole, critical, spot, face, cross);
    }

    public sealed partial class CampaignEdgeTrack
    {
        // The battle adapter supplies authoritative context and a stable key for the triggering roll or action.
        public bool TryApply(Guid pilot, string opportunity, CampaignEdgeUse use, CampaignEdgeFacts facts, out CampaignEdgeEffect effect)
        {
            bool ordinaryAttack = facts.Window == CampaignEdgeWindow.AttackAfterDice ||
                facts.Window == CampaignEdgeWindow.PhysicalAfterDice;
            bool groundMovement = (facts.Ground || facts.Sprint) && facts.Window == CampaignEdgeWindow.Movement;
            bool validRoll = facts.OriginalRoll is >= 2 and <= 12;
            var eligible = use switch
            {
                CampaignEdgeUse.AttackBonus when ordinaryAttack && validRoll => new CampaignEdgeEffect(1, attack: 1),
                CampaignEdgeUse.MotiveReroll when facts.Window == CampaignEdgeWindow.MotiveAfterDice && validRoll => new(1, reroll: true),
                CampaignEdgeUse.CriticalReroll when facts.Window == CampaignEdgeWindow.CriticalAfterDice && validRoll => new(1, reroll: true),
                CampaignEdgeUse.Assassin when facts.Window == CampaignEdgeWindow.WeaponBeforeDice && facts.RearTarget => new(1, damage: 1),
                CampaignEdgeUse.ForwardObserver when facts.Window == CampaignEdgeWindow.Spotting => new(1, spot: true),
                CampaignEdgeUse.Marksman when ordinaryAttack && facts.WeaponAttack && facts.Hit && facts.OriginalRoll == 11 => new(1, critical: true),
                CampaignEdgeUse.JumpingJack when facts.Window == CampaignEdgeWindow.WeaponBeforeDice && facts.Jumped && facts.ShortRange => new(1, jumpPenalty: 1),
                CampaignEdgeUse.Patient when ordinaryAttack && facts.Standstill && validRoll => new(1, reroll: true, whole: true),
                CampaignEdgeUse.Cautious when facts.Window == CampaignEdgeWindow.CombatStart => new(1, face: true),
                CampaignEdgeUse.Protector when facts.Window == CampaignEdgeWindow.FriendlyDamage && facts.FriendlySmaller &&
                    facts.DistanceHexes is >= 0 and <= 1 && facts.IncomingDamage > 0 => new(1, prevention: 1),
                CampaignEdgeUse.CoolantFlush when facts.Window == CampaignEdgeWindow.EndPhase &&
                    facts.Requested is 1 or 2 && facts.Heat >= facts.Requested => new(facts.Requested, heat: facts.Requested),
                CampaignEdgeUse.Bulwark when facts.Window == CampaignEdgeWindow.PhysicalDamage && facts.IncomingDamage > 0 => new(1, prevention: 1),
                CampaignEdgeUse.MeleeSpecialist when facts.Window == CampaignEdgeWindow.PhysicalAfterDice && validRoll => new(1, reroll: true),
                CampaignEdgeUse.Nimble when groundMovement => new(facts.SprintedTmm >= 3 ? 2 : 1, tmm: 1, cross: true),
                CampaignEdgeUse.SpeedDemon when groundMovement => new(1, move: facts.Sprint ? 4 : 2),
                _ => default
            };
            effect = default;
            if (eligible.Tokens == 0 || !TrySpend(pilot, opportunity, use, eligible.Tokens)) return false;
            effect = eligible;
            return true;
        }
    }
}
