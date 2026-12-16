using System;

namespace AlphaStrike.Battlefield
{
    public enum HexDirection { North, NorthEast, SouthEast, South, SouthWest, NorthWest }

    public readonly struct Hex : IEquatable<Hex>
    {
        public readonly int Q;
        public readonly int R;
        public int S => -Q - R;

        public Hex(int q, int r) { Q = q; R = r; }

        public static Hex FromOffset(int column, int row) => new Hex(column, row - (column >> 1));
        public (int Column, int Row) ToOffset() => (Q, R + (Q >> 1));

        public Hex Neighbor(HexDirection direction) => direction switch
        {
            HexDirection.North => new Hex(Q, R + 1),
            HexDirection.NorthEast => new Hex(Q + 1, R),
            HexDirection.SouthEast => new Hex(Q + 1, R - 1),
            HexDirection.South => new Hex(Q, R - 1),
            HexDirection.SouthWest => new Hex(Q - 1, R),
            HexDirection.NorthWest => new Hex(Q - 1, R + 1),
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };

        public int Distance(Hex other) =>
            Math.Max(Math.Abs(Q - other.Q), Math.Max(Math.Abs(R - other.R), Math.Abs(S - other.S)));

        // Centers in the X/Z plane, using unit circumradius.
        public (double X, double Z) ToPlane() => (1.5 * Q, Math.Sqrt(3) * (R + Q * 0.5));

        public static Hex FromPlane(double x, double z)
        {
            double q = x * (2.0 / 3);
            double r = z / Math.Sqrt(3) - q / 2;
            double s = -q - r;
            int iq = (int)Math.Round(q), ir = (int)Math.Round(r), iz = (int)Math.Round(s);
            double dq = Math.Abs(iq - q), dr = Math.Abs(ir - r), ds = Math.Abs(iz - s);
            if (dq > dr && dq > ds) iq = -ir - iz;
            else if (dr > ds) ir = -iq - iz;
            return new Hex(iq, ir);
        }

        public bool Equals(Hex other) => Q == other.Q && R == other.R;
        public override bool Equals(object obj) => obj is Hex other && Equals(other);
        public override int GetHashCode() => unchecked(Q * 397 ^ R);
    }
}
