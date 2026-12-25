using System;
using System.Linq;

namespace AlphaStrike.Battlefield
{
    public enum ContractKind { Expedition, Garrison, Raid, Invasion }
    public enum ContractEmployer { Civilian, Planetary, Subcontract, Corporation, House, Noble }
    public enum ContractTerm { Pay, Transport, Support, Salvage, Command }
    public enum ContractCommand { Integrated, House, Liaison, Independent }
    public enum ContractOutcome { Open, Success, Failure, EmergencyTermination, Breach }
    public enum TrackOutcome { Pending, Success, Failure, DebtSkip }

    public static class ContractRules
    {
        private static readonly int[][] steps =
        {
            new[] { 0, 50, 55, 60, 70, 80, 90, 100, 110, 120, 130, 140, 150, 160, 170, 180, 190, 200 },
            new[] { -1, -1, -1, -1, -1, 0, 25, 50, 75, 100 },
            new[] { 0, 0, 20, 40, 60, 70, 80, 90, 100, 10, 20, 30, 40, 50, 75, 100 },
            new[] { -1, 0, -1, -2, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 },
            new[] { -1, -1, -1, 0, -1, -1, -1, 1, 2, -1, -1, 3 }
        };

        public static bool Available(ContractTerm term, int step) =>
            step > 0 && step < steps[(int)term].Length && steps[(int)term][step] != -1;
        public static int Value(ContractTerm term, int step) => steps[(int)term][step];
        public static int Adjacent(ContractTerm term, int step, int direction)
        {
            for (int i = step + direction; i > 0 && i < steps[(int)term].Length; i += direction)
                if (Available(term, i)) return i;
            return step;
        }

        public static int NegotiationAllowance(int scale, int reputation) => Math.Clamp(reputation, 0, scale * 2);

        public static string NegotiationBlock(int[] initial, int[] desired, int scale, int reputation) =>
            NegotiationBlock(initial, desired, scale, reputation, out _, out _);

        public static string NegotiationBlock(int[] initial, int[] desired, int scale, int reputation,
            out int remaining, out int total)
        {
            remaining = total = 0;
            if (initial?.Length != 5 || desired?.Length != 5 || scale is < 1 or > 3)
                return "Five valid contract terms and a supported Scale are required.";
            int increases = 0, exchanges = 0;
            total = NegotiationAllowance(scale, reputation);
            for (int i = 0; i < desired.Length; i++)
            {
                if (!Available((ContractTerm)i, desired[i])) return "A proposed term lands on an unavailable step.";
                int delta = desired[i] - initial[i];
                if (delta > scale) return "An individual term cannot improve by more steps than the contract Scale.";
                if (delta > 0) increases += delta;
                else exchanges += -delta / 2;
            }
            total += Math.Min(exchanges, 2);
            remaining = total - increases;
            return remaining < 0
                ? "Insufficient reputation and two-for-one exchanges for those terms." : null;
        }

        public static ContractKind Kind(int roll) => roll <= 4 ? ContractKind.Expedition : roll <= 6 ? ContractKind.Garrison :
            roll <= 9 ? ContractKind.Raid : ContractKind.Invasion;
        public static int Duration(ContractKind kind) => kind is ContractKind.Raid or ContractKind.Expedition ? 3 : 6;
        public static ContractEmployer Employer(int roll) => roll switch
        {
            2 => ContractEmployer.Civilian, 3 or 10 => ContractEmployer.Planetary, 4 or 12 => ContractEmployer.Subcontract,
            5 or 9 => ContractEmployer.Corporation, 8 => ContractEmployer.Noble, _ => ContractEmployer.House
        };
        public static int Initial(ContractTerm term, int roll, ContractKind kind, ContractEmployer employer)
        {
            int offer = term switch
            {
                ContractTerm.Pay => (roll == 12 ? 8 : (roll + 4) / 2) + (employer switch
                {
                    ContractEmployer.Civilian => -2, ContractEmployer.Subcontract => -1,
                    ContractEmployer.House => 1, ContractEmployer.Corporation => 2, _ => 0
                }) + (kind == ContractKind.Garrison ? 1 : kind == ContractKind.Invasion ? -1 : 0),
                ContractTerm.Transport => Band(roll, 5) + (employer switch
                {
                    ContractEmployer.Civilian => -1, ContractEmployer.Corporation or ContractEmployer.House => 1, _ => 0
                }) + (kind == ContractKind.Garrison ? 1 : kind == ContractKind.Invasion ? -1 : 0),
                ContractTerm.Support => Band(roll, 3) + (employer switch
                {
                    ContractEmployer.Civilian or ContractEmployer.Corporation => -2, ContractEmployer.Planetary => 1,
                    ContractEmployer.House => 2, _ => 0
                }) + (kind == ContractKind.Expedition ? 1 : kind == ContractKind.Invasion ? 2 : 0),
                ContractTerm.Salvage => Band(roll, 3) + (employer switch
                {
                    ContractEmployer.Civilian => 4, ContractEmployer.Corporation => 2, ContractEmployer.Planetary => 1,
                    ContractEmployer.House => -2, _ => 0
                }) + (kind == ContractKind.Raid ? -1 : kind == ContractKind.Garrison ? -2 : kind == ContractKind.Invasion ? 1 : 0),
                _ => (roll <= 5 ? 3 : roll <= 7 ? 7 : roll <= 9 ? 8 : 11) + (employer switch
                {
                    ContractEmployer.Civilian => 4, ContractEmployer.Subcontract => 3, ContractEmployer.House => -3, _ => 0
                }) + (kind == ContractKind.Invasion ? -2 : kind == ContractKind.Expedition ? 2 : 0)
            };
            if (term == ContractTerm.Command) return offer <= 3 ? 3 : offer <= 7 ? 7 : offer <= 10 ? 8 : 11;
            offer = Math.Clamp(offer, 1, steps[(int)term].Length - 1);
            while (!Available(term, offer)) offer += offer < 7 ? 1 : -1;
            return offer;
        }

        private static int Band(int die, int first) => first + (die <= 5 ? 0 : die <= 7 ? 1 : die <= 9 ? 2 : die <= 11 ? 3 : 4);

        public static int TrackCount(ContractKind kind, int roll) => kind switch
        {
            ContractKind.Raid or ContractKind.Expedition => roll <= 8 ? 1 : roll <= 11 ? 2 : 3,
            ContractKind.Invasion => roll <= 5 ? 2 : roll <= 7 ? 3 : roll <= 9 ? 4 : roll <= 11 ? 5 : 6,
            _ => roll <= 4 ? 0 : roll <= 6 ? 1 : roll <= 8 ? 2 : roll == 9 ? 3 : roll == 10 ? 4 : 5
        };

        // Compact encodings of the monthly counts in the three- and six-month intensity schedules.
        private static readonly string[][] three =
        {
            new[] { "010", "011", "012" }, new[] { "010", "011", "111" }, new[] { "010", "011", "111" },
            new[] { "001", "101", "021" }, new[] { "001", "002", "201" }, new[] { "100", "020", "210" }
        };
        private static readonly string[][] six =
        {
            new[] { "001000", "010100", "010101", "010111", "011111", "111111" },
            new[] { "000010", "001010", "010110", "011110", "011102", "021111" },
            new[] { "010000", "001001", "011100", "001111", "020201", "002112" },
            new[] { "100000", "011000", "000111", "020101", "021011", "011211" },
            new[] { "000001", "000110", "020100", "002011", "022100", "011202" },
            new[] { "000100", "002000", "000210", "021010", "000221", "012210" }
        };
        public static int[] Schedule(int months, int total, int die) => total == 0 ? new int[months] :
            (months == 3 ? three : six)[die - 1][total - 1].Select(c => c - '0').ToArray();

        private static readonly MissionKind[][] missions =
        {
            new[] { MissionKind.Recon, MissionKind.Recon, MissionKind.Pursuit, MissionKind.Flank, MissionKind.Strike, MissionKind.Retreat },
            new[] { MissionKind.Pursuit, MissionKind.MeetingEngagement, MissionKind.Recon, MissionKind.Pushback, MissionKind.Strike, MissionKind.Pursuit },
            new[] { MissionKind.Pushback, MissionKind.Breakthrough, MissionKind.Recon, MissionKind.Strike, MissionKind.ObjectiveRaid, MissionKind.ObjectiveRaid },
            new[] { MissionKind.Assault, MissionKind.Breakthrough, MissionKind.Flank, MissionKind.MeetingEngagement,
                MissionKind.MeetingEngagement, MissionKind.Pushback }
        };
        public static MissionKind Mission(ContractKind kind, int die) => missions[(int)kind][die - 1];
        public static bool Attacker(ContractKind kind, MissionKind mission, int roll) => kind switch
        {
            ContractKind.Expedition => mission is MissionKind.Recon or MissionKind.Strike,
            ContractKind.Garrison => roll == 1,
            ContractKind.Raid => roll >= 2,
            _ => roll >= 3
        };
        public static bool Won(int objectives, int vp, int opposingVp) => objectives > 0 && vp > opposingVp;
        public static long CombatPay(int scale, int complete, int total, int opposingComplete, int vp, int opposingVp, bool losses)
        {
            if (complete == 0 && !losses) return 0;
            bool success = Won(complete, vp, opposingVp);
            return scale * (success && complete == total && (total != 1 || opposingComplete == 0)
                ? 7_500_000L : success ? 5_000_000L : 2_500_000L);
        }
        public static long MonthlyPay(int scale, int payStep) => 5_000_000L * scale * Value(ContractTerm.Pay, payStep) / 100;
        public static int HireWeight(int dice) => dice <= 5 ? 1 : dice <= 7 ? 2 : dice <= 10 ? 3 : 4;
        public static int HireSkill(int experience, int die) => (experience <= 5 ? 5 : experience <= 8 ? 4 : 3) - (die <= 2 ? 0 : 1);
        public static long HireQuote(int size, int experience) => 10_000L *
            ((size <= 2 ? 100 : 200) + (experience <= 5 ? 0 : experience <= 8 ? 50 : 200));
    }
}
