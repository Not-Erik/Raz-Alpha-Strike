using System;

namespace AlphaStrike.Battlefield
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class CheckpointOptionalAttribute : Attribute { }

    public enum TacticalLoss { None, CriticalDestroyed, CrewKilled, Ammunition, Crash }

    public struct CampaignUnitCondition
    {
        public int Armor, Structure, Engine, FireControl, Movement, Weapon, Motive;
        public int Ground, Jump, Swim, JumpTmm, WeaponHitsBeforeEngine;
        public bool HasMobility;

        public UnitReadout Readout(UnitProfile profile) => new(profile, profile.Armor - Armor, profile.Structure - Structure,
            HeatStage.Cool, Engine, FireControl, Movement, Weapon);
    }

    public struct CampaignBattleModifiers
    {
        public bool ExposedInWoods, OpposingCriticalReroll, OpposingInitiativeReroll;
        public int OpposingInitiativeBonus;
    }

    public readonly struct CampaignWeather
    {
        public readonly BattlefieldTemperature Temperature;
        public readonly BattlefieldAtmosphere Atmosphere;
        public readonly decimal Gravity;

        public CampaignWeather(BattlefieldTemperature temperature, BattlefieldAtmosphere atmosphere, decimal gravity) =>
            (Temperature, Atmosphere, Gravity) = (temperature, atmosphere, gravity);

        public BattlefieldEnvironment Create(bool enabled = true, bool fire = true) =>
            new(enabled, temperature: Temperature, atmosphere: Atmosphere, gravity: Gravity > 0 ? Gravity : 1, fireRules: fire);
    }

    public sealed partial class BattleTurn
    {
        [CheckpointOptional] private CampaignBattleModifiers campaignModifiers;
        [CheckpointOptional] private bool campaignCriticalSpent, campaignInitiativeSpent;
        [CheckpointOptional] private CampaignEdgeTrack campaignEdge;
        [CheckpointOptional] private int campaignEdgeOpportunity;
        [CheckpointOptional] private int campaignEndEdgeSlot;

        internal void InstallCampaignEdge(CampaignEdgeTrack edge) => campaignEdge = edge?.Copy();
        public int CampaignEdgeRemaining(UnitState unit) => unit?.Pilot is { } pilot ? campaignEdge?.Remaining(pilot.Id) ?? 0 : 0;
        internal bool CanUseCampaignEdge(UnitState unit, CampaignEdgeUse use) =>
            unit?.Pilot is { } pilot && campaignEdge?.Available(pilot.Id, use) == true;

        public bool AutomatesCampaignEdge(UnitState unit) => unit?.Pilot is { } pilot && campaignEdge?.AutoEnabled(pilot.Id) == true;

        private bool RequestCoolantFlush()
        {
            if (campaignEdge == null) return false;
            while (campaignEndEdgeSlot < roster.AllUnits.Count)
            {
                var unit = roster.AllUnits[campaignEndEdgeSlot++];
                if (!CanChooseEndOption(unit) || !unit.TracksHeat || unit.Readout.Heat == HeatStage.Cool ||
                    !CanUseCampaignEdge(unit, CampaignEdgeUse.CoolantFlush)) continue;
                int available = Math.Min(2, Math.Min(CampaignEdgeRemaining(unit), (int)unit.Readout.Heat));
                PendingCombatReaction = new CombatReaction(CombatReactionKind.EdgeCoolant, unit, new AttackDeclaration(null, unit),
                    available, criticalRoll: $"Current heat {(int)unit.Readout.Heat}");
                return true;
            }
            return false;
        }

        private bool RespondCoolant(CombatReaction prompt, int choice)
        {
            if (choice < 0 || choice > prompt.Available || !CanChooseEndOption(prompt.Unit)) return false;
            var unit = prompt.Unit;
            var before = unit.Readout;
            if (choice != 0)
            {
                if (!UseCampaignEdge(unit, CampaignEdgeUse.CoolantFlush,
                    new CampaignEdgeFacts { Window = CampaignEdgeWindow.EndPhase, Heat = (int)before.Heat, Requested = choice }, out var effect)) return false;
                unit.UpdateReadout(before.Armor, before.Structure, (HeatStage)((int)before.Heat - effect.HeatReduction));
                Log($"{BattleDamage.Name(unit)} Coolant Flush: {(int)before.Heat} → {(int)unit.Readout.Heat} heat.");
            }
            PendingCombatReaction = null;
            return true;
        }

        private bool UseCampaignEdge(UnitState unit, CampaignEdgeUse use, CampaignEdgeFacts facts, out CampaignEdgeEffect effect)
        {
            effect = default;
            if (!CanUseCampaignEdge(unit, use) || !campaignEdge.TryApply(unit.Pilot.Id, $"battle/{++campaignEdgeOpportunity}", use, facts, out effect)) return false;
            Log($"{BattleDamage.Name(unit)} spends {effect.Tokens} Edge · {use}. {CampaignEdgeRemaining(unit)} left.");
            return true;
        }

        internal void InstallCampaignModifiers(CampaignBattleModifiers modifiers) => campaignModifiers = modifiers;
        internal int CampaignInitiativeBonus(Team side) => side == Team.Enemy ? campaignModifiers.OpposingInitiativeBonus : 0;
        internal bool CampaignWoodsExposed(UnitState unit) => campaignModifiers.ExposedInWoods && unit?.Team == Team.Allied;

        internal bool UseCampaignCriticalReroll(UnitState target)
        {
            if (target.Team != Team.Allied || !campaignModifiers.OpposingCriticalReroll || campaignCriticalSpent) return false;
            campaignCriticalSpent = true;
            Log("Command complication: the opposing force rerolls the critical result.");
            return true;
        }

        private void CampaignInitiativeReaction(int modifier)
        {
            if (!campaignModifiers.OpposingInitiativeReroll || campaignInitiativeSpent || Number != 1 || EnemyRoll >= AlliedRoll) return;
            campaignInitiativeSpent = true;
            int first = D6(), second = D6();
            EnemyRoll = first + second + modifier;
            Log($"Command complication: opposing initiative reroll {first}+{second} ({modifier:+0;-0;0}) = {EnemyRoll}.");
        }
    }
}
