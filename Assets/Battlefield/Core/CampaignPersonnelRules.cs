using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public enum CampaignPilotFate { Fit, Wounded, Killed }
    public enum CampaignTraining { Skill, Edge, EdgeAbilities }
    public enum CampaignEdgeUse
    {
        AttackBonus, MotiveReroll, CriticalReroll, Assassin, ForwardObserver, Marksman, JumpingJack,
        Patient, Cautious, Protector, CoolantFlush, Bulwark, MeleeSpecialist, Nimble, SpeedDemon
    }

    public static class CampaignPersonnelRules
    {
        public const long MvpBonus = 200_000, HealingPerWound = 300_000;
        public const int WoundsPerInjury = 3;
        private static readonly int[] SkillThresholds = { 3400, 1900, 900, 400, 0 };
        private static readonly int[] EdgeThresholds = { 0, 60, 120, 200, 300, 420, 560, 720, 900, 1100 };
        private static readonly int[] AbilityThresholds = { 60, 180, 360, 600, 900 };

        // Battle armor uses the published half-cost schedule. Credits are measured in whole C-Bills.
        public static long Threshold(CampaignTraining training, int level, bool battleArmor = false)
        {
            int sp = training switch
            {
                CampaignTraining.Skill when level is >= 0 and <= 4 => SkillThresholds[level],
                CampaignTraining.Edge when level is >= 1 and <= 10 => EdgeThresholds[level - 1],
                CampaignTraining.EdgeAbilities when level is >= 1 and <= 5 => AbilityThresholds[level - 1],
                _ => throw new ArgumentOutOfRangeException(nameof(level))
            };
            return (battleArmor ? sp / 2L : sp) * CampaignCalendarEngine.CbillsPerSupportPoint;
        }

        public static long PrepThreshold(int skill, bool battleArmor = false)
        {
            int sp = skill switch { 7 => 0, 6 => 50, 5 => 150, 4 => 350, _ => throw new ArgumentOutOfRangeException(nameof(skill)) };
            return (battleArmor ? sp / 2L : sp) * CampaignCalendarEngine.CbillsPerSupportPoint;
        }

        public static int EdgeRating(long credit, bool battleArmor = false)
        {
            int level = 1;
            while (level < 10 && credit >= Threshold(CampaignTraining.Edge, level + 1, battleArmor)) level++;
            return level;
        }

        public static int AbilitySlots(long credit, bool battleArmor = false)
        {
            int level = 0;
            while (level < 5 && credit >= Threshold(CampaignTraining.EdgeAbilities, level + 1, battleArmor)) level++;
            return level;
        }

        public static CampaignPilotFate Survival(bool destroyed, bool killedCritical, bool stunned, int woundRoll = 0)
        {
            if (killedCritical) return CampaignPilotFate.Killed;
            if (!destroyed) return stunned ? CampaignPilotFate.Wounded : CampaignPilotFate.Fit;
            if (woundRoll is < 2 or > 12) throw new ArgumentOutOfRangeException(nameof(woundRoll));
            if (woundRoll <= 3) return CampaignPilotFate.Killed;
            return woundRoll < 6 || stunned ? CampaignPilotFate.Wounded : CampaignPilotFate.Fit;
        }

        public static int InitiativeCompensation(bool hasOwnCommandAbility, bool hasOpposingCommandAbility) =>
            !hasOwnCommandAbility && hasOpposingCommandAbility ? 1 : 0;

        public static long CombatShare(long allocation, int halfShares, bool battleArmor)
        {
            if (allocation < 0 || halfShares < 1) throw new ArgumentOutOfRangeException(nameof(allocation));
            int share = battleArmor ? 1 : 2;
            return Math.Min(1_000_000L * share / 2, allocation / halfShares * share +
                allocation % halfShares * share / halfShares);
        }
    }

    // An isolated sortie budget; only an authoritative tactical caller may supply a verified opportunity.
    public sealed partial class CampaignEdgeTrack
    {
        private readonly HashSet<(Guid Pilot, string Opportunity)> spent = new();
        private readonly Dictionary<Guid, int> tokens = new();
        private readonly Dictionary<Guid, HashSet<CampaignEdgeUse>> learned = new();
        private readonly HashSet<Guid> automated = new();

        public void Register(Guid pilotId, int rating, IEnumerable<CampaignEdgeUse> abilities, bool autoUse = false)
        {
            if (pilotId == Guid.Empty || rating is < 1 or > 10 || tokens.ContainsKey(pilotId))
                throw new ArgumentException("Invalid or duplicate sortie pilot.");
            tokens.Add(pilotId, rating);
            learned.Add(pilotId, new HashSet<CampaignEdgeUse>(abilities ?? Array.Empty<CampaignEdgeUse>()));
            if (autoUse) automated.Add(pilotId);
        }

        public bool AutoEnabled(Guid pilotId) => automated.Contains(pilotId);

        public int Remaining(Guid pilotId) => tokens.GetValueOrDefault(pilotId);

        internal CampaignEdgeTrack Copy()
        {
            var copy = new CampaignEdgeTrack();
            foreach (var entry in tokens)
            {
                copy.tokens.Add(entry.Key, entry.Value);
                copy.learned.Add(entry.Key, new HashSet<CampaignEdgeUse>(learned[entry.Key]));
            }
            copy.automated.UnionWith(automated);
            return copy;
        }

        internal bool Available(Guid pilot, CampaignEdgeUse use) => Remaining(pilot) > 0 &&
            (use <= CampaignEdgeUse.CriticalReroll || learned[pilot].Contains(use));

        private bool TrySpend(Guid pilotId, string opportunity, CampaignEdgeUse use, int magnitude)
        {
            if (string.IsNullOrWhiteSpace(opportunity) || !Enum.IsDefined(typeof(CampaignEdgeUse), use) ||
                !learned.TryGetValue(pilotId, out var abilities) || use > CampaignEdgeUse.CriticalReroll && !abilities.Contains(use))
                return false;
            bool variable = use is CampaignEdgeUse.CoolantFlush or CampaignEdgeUse.Nimble;
            if (magnitude < 1 || magnitude > (variable ? 2 : 1) || Remaining(pilotId) < magnitude ||
                !spent.Add((pilotId, opportunity))) return false;
            tokens[pilotId] -= magnitude;
            return true;
        }

        // The adjusted total can hit, while the original dice still determine natural critical triggers.
        public static (int Total, bool NaturalTwelve) ApplyAttackBonus(int original)
        {
            if (original is < 2 or > 12) throw new ArgumentOutOfRangeException(nameof(original));
            return (original + 1, original == 12);
        }
    }
}
