using System;
using System.Collections.Generic;

namespace AlphaStrike.Battlefield
{
    public readonly struct ArtilleryProfile
    {
        public string Code { get; }
        public int Shots { get; }
        public int MaximumRange { get; }
        public int Damage { get; }
        public int OuterDamage { get; }
        public int Radius => OuterDamage > 0 ? 2 : 1;
        public bool IsCannon { get; }
        public bool Minimal { get; }
        public bool SupportsHoming => Code is "ART-AIS" or "ART-AC";

        private ArtilleryProfile(string code, int shots, int range, int damage, int outer, bool cannon, bool minimal)
        {
            Code = code; Shots = shots; MaximumRange = range; Damage = damage; OuterDamage = outer;
            IsCannon = cannon; Minimal = minimal;
        }

        internal static IReadOnlyList<ArtilleryProfile> From(UnitProfile profile)
        {
            var result = new List<ArtilleryProfile>();
            if (profile == null) return result.AsReadOnly();
            foreach (var tag in profile.Sua)
            {
                string code = tag.Code;
                if (code?.StartsWith("ART-", StringComparison.Ordinal) != true) continue;
                int end = code.Length;
                while (end > 4 && char.IsDigit(code[end - 1])) end--;
                int start = code.StartsWith("ART-CM", StringComparison.Ordinal) ? code.IndexOf('/', 6) : end;
                if (start < 0) start = code.Length;
                int shots = int.TryParse(code.AsSpan(start == code.Length || code[start] != '/' ? start : start + 1), out int count)
                    ? Math.Max(0, count) : 1;
                string type = code.Substring(0, start).TrimEnd(' ');
                var spec = type switch
                {
                    "ART-AIS" or "ART-AC" or "ART-S" => (int.MaxValue, 2, 0, false, false),
                    "ART-TC" => (12, 0, 0, true, true),
                    "ART-SC" => (12, 1, 0, true, false),
                    "ART-LTC" => (21, 2, 0, true, false),
                    "ART-BA" or "ART-T" => (int.MaxValue, 1, 0, false, false),
                    "ART-LT" => (int.MaxValue, 3, 1, false, false),
                    "ART-CM5" => (int.MaxValue, 5, 0, false, false),
                    "ART-CM7" => (int.MaxValue, 7, 2, false, false),
                    "ART-CM9" => (int.MaxValue, 9, 4, false, false),
                    "ART-CM12" => (int.MaxValue, 12, 5, false, false),
                    _ => (0, 0, 0, false, false)
                };
                if (spec.Item1 > 0 && shots > 0)
                    result.Add(new ArtilleryProfile(type, shots, spec.Item1, spec.Item2, spec.Item3, spec.Item4, spec.Item5));
            }
            return result.AsReadOnly();
        }
    }

    public readonly struct ArtilleryPreview
    {
        public string Reason { get; }
        public bool Legal => Reason == null && Profile.Code != null;
        public Hex Point { get; }
        public ArtilleryProfile Profile { get; }
        public int Number { get; }
        public int Distance { get; }
        public UnitState Spotter { get; }
        public DamagePotential Inner { get; }
        public DamagePotential Outer { get; }
        public int FlightTurns { get; }
        public bool Homing { get; }
        internal bool OffBoard => FlightTurns > 0;
        public double HitChance => Legal ? CombatGeometry.SuccessfulRolls(Number) / 36.0 : 0;

        internal ArtilleryPreview(string reason, Hex point = default, ArtilleryProfile profile = default,
            int number = 0, int distance = 0, UnitState spotter = null, DamagePotential inner = default, DamagePotential outer = default, int flightTurns = 0, bool homing = false)
        {
            Reason = reason; Point = point; Profile = profile; Number = number; Distance = distance;
            Spotter = spotter; Inner = inner; Outer = outer; FlightTurns = flightTurns; Homing = homing;
        }

        internal ArtilleryPreview WithNumber(int number) => new(Reason, Point, Profile, number, Distance, Spotter, Inner, Outer, FlightTurns, Homing);

        internal static int FlightTime(ArtilleryProfile profile, int distance)
        {
            int inches = distance * 2;
            if (inches <= 42) return 0;
            if (profile.Code?.StartsWith("ART-CM", StringComparison.Ordinal) == true) return 1 + inches / 170;
            return inches <= 90 ? 1 : inches <= 170 ? 2 : inches <= 240 ? 3 : inches <= 300 ? 4 : 5;
        }

        internal Hex Scatter(int roll, HexDirection direction)
        {
            var adjacent = Point.Neighbor(direction);
            int miss = Math.Max(0, Number - roll);
            // The hex adapter uses the owner's nearer-hex ruling for odd-inch cannon scatter.
            int steps = Profile.IsCannon || OffBoard ? miss / 2 : miss;
            return new Hex(Point.Q + (adjacent.Q - Point.Q) * steps, Point.R + (adjacent.R - Point.R) * steps);
        }
    }
}
