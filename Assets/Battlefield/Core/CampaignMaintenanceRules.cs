using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum CampaignRepairLevel { Fit, Armor, StructureOrCritical, Crippled, RecoverableDestroyed, Lost }

    public static class CampaignMaintenanceRules
    {
        public const long StandardReloadCost = 200_000;

        public static long RepairCost(decimal tons, CampaignRepairLevel level, bool clanOrMixed, bool vehicleOrBattleArmor)
        {
            if (tons <= 0) throw new ArgumentOutOfRangeException(nameof(tons));
            decimal sp = level switch
            {
                CampaignRepairLevel.Armor => tons / 2,
                CampaignRepairLevel.StructureOrCritical => tons * 2,
                CampaignRepairLevel.Crippled => tons * 3,
                CampaignRepairLevel.RecoverableDestroyed => tons * 5,
                _ => throw new ArgumentOutOfRangeException(nameof(level))
            };
            if (clanOrMixed) sp = decimal.Ceiling(sp * 1.5m);
            if (vehicleOrBattleArmor) sp = decimal.Ceiling(sp / 2);
            return checked((long)decimal.Ceiling(sp * CampaignCalendarEngine.CbillsPerSupportPoint));
        }

        public static bool ImmediateRepair(CampaignRepairLevel level, bool omni) => level == CampaignRepairLevel.Armor ||
            omni && level == CampaignRepairLevel.StructureOrCritical;

        public static long OmniCost(decimal tons) => tons > 0 ? checked((long)decimal.Ceiling(tons * 5_000m)) :
            throw new ArgumentOutOfRangeException(nameof(tons));

        public static int? RecoveryTarget(UnitKind kind) => kind switch
        {
            UnitKind.BattleMech => 4,
            UnitKind.IndustrialMech or UnitKind.CombatVehicle or UnitKind.Vtol => 6,
            UnitKind.SupportVehicle => 8,
            _ => null
        };

        public static bool CatastrophicLoss(UnitProfile profile, bool crash, bool ammoOrFuel) =>
            crash || ammoOrFuel && !profile.HasAnyAbility("CASE", "CASEII") || profile.IsInfantry;

        public static DamagePotential UnrearmedDamage(DamagePotential weaponDamage) =>
            new(Math.Max(0, weaponDamage.Points - 1));

        private static readonly string[] AmmoAbilities = { "AC", "ART", "ATM", "IATM", "BOMB", "FLK", "HT",
            "IF", "LRM", "MSL", "SRM", "TOR", "AMS", "C3RS", "MDS", "NARC", "CNARC", "INARC", "SNARC",
            "RSD", "PNT", "REAR", "TUR" };

        internal static bool RequiresAmmo(string code) => code != null && AmmoAbilities.Any(prefix =>
            code.StartsWith(prefix, StringComparison.Ordinal) &&
            (code.Length == prefix.Length || code[prefix.Length] is '(' or '-' or ' ' || char.IsDigit(code[prefix.Length])));
    }
}
