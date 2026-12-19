using System;

namespace AlphaStrike.Battlefield
{
    public enum AiDifficulty { Normal, Easy, Hard, Expert }

    internal readonly struct AiDepth
    {
        internal readonly double Search, Risk;
        internal readonly int AlternateShots, MaximumOverheat;

        private AiDepth(double search, double risk, int alternateShots, int overheat)
        { Search = search; Risk = risk; AlternateShots = alternateShots; MaximumOverheat = overheat; }

        internal static AiDepth For(AiDifficulty value) => value switch
        {
            AiDifficulty.Easy => new AiDepth(0.55, 0.72, 2, 1),
            AiDifficulty.Hard => new AiDepth(1.45, 1.13, int.MaxValue, int.MaxValue),
            AiDifficulty.Expert => new AiDepth(1.9, 1.24, int.MaxValue, int.MaxValue),
            _ => new AiDepth(1, 1, int.MaxValue, int.MaxValue)
        };

        internal int Count(int original, int minimum, int maximum) =>
            Math.Clamp((int)Math.Round(original * Search, MidpointRounding.AwayFromZero), minimum, maximum);
    }
}
