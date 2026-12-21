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
