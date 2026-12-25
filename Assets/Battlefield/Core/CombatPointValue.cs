using System;

namespace AlphaStrike.Battlefield
{
    public static class CombatPointValue
    {
        // Scenario reinforcements may have no printed PV. Match the mission ledger without pricing them.
        internal static long MissionValue(UnitProfile profile, int? skill = null) =>
            profile.Pv == 0 ? 0 : Adjust(profile.Pv, skill ?? profile.Skill);

        public static long Adjust(int printedPv, int skill)
        {
            if (printedPv < 1) throw new ArgumentOutOfRangeException(nameof(printedPv));
            if (skill is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(skill));

            // AS:CE p. 29. Use Skill 4 PV to choose the band for every step.
            int perStep = skill < 4 ? Math.Max(1, (int)(((long)printedPv + 2) / 5)) :
                Math.Max(1, (printedPv - 5) / 10 + 1);
            return Math.Max(1, printedPv + (long)(4 - skill) * perStep);
        }
    }
}
