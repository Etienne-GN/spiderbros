namespace SpiderCore;

// 16.16 fixed-point scalar. The whole sim runs on this (never float/double) so that two
// machines stepping the same inputs stay bit-identical -- lockstep netplay depends on it.
public readonly struct Fx : IComparable<Fx>, IEquatable<Fx>
{
    public const int FractionBits = 16;
    public const int Scale = 1 << FractionBits;

    public readonly int Raw;
    public Fx(int raw) => Raw = raw;

    public static readonly Fx Zero = new(0);
    public static readonly Fx One = new(Scale);
    public static readonly Fx Half = new(Scale / 2);

    public static Fx FromInt(int v) => new(v << FractionBits);
    // Rounded num/den, for writing tuning constants as exact fractions: Fx.Frac(35, 100) = 0.35.
    public static Fx Frac(int num, int den) => new((int)(((long)num * Scale * 2 + den) / (2L * den)));

    public int ToInt() => Raw >> FractionBits;            // floor
    public int Round() => (Raw + Scale / 2) >> FractionBits;
    public float ToFloat() => Raw / (float)Scale;          // view layer only, never in the sim

    public static Fx operator +(Fx a, Fx b) => new(a.Raw + b.Raw);
    public static Fx operator -(Fx a, Fx b) => new(a.Raw - b.Raw);
    public static Fx operator -(Fx a) => new(-a.Raw);
    public static Fx operator *(Fx a, Fx b) => new((int)(((long)a.Raw * b.Raw) >> FractionBits));
    public static Fx operator *(Fx a, int b) => new(a.Raw * b);
    public static Fx operator *(int b, Fx a) => new(a.Raw * b);
    public static Fx operator /(Fx a, Fx b) => b.Raw == 0 ? Zero : new((int)(((long)a.Raw << FractionBits) / b.Raw));
    public static Fx operator /(Fx a, int b) => b == 0 ? Zero : new(a.Raw / b);

    public static bool operator ==(Fx a, Fx b) => a.Raw == b.Raw;
    public static bool operator !=(Fx a, Fx b) => a.Raw != b.Raw;
    public static bool operator <(Fx a, Fx b) => a.Raw < b.Raw;
    public static bool operator >(Fx a, Fx b) => a.Raw > b.Raw;
    public static bool operator <=(Fx a, Fx b) => a.Raw <= b.Raw;
    public static bool operator >=(Fx a, Fx b) => a.Raw >= b.Raw;

    public static Fx Abs(Fx a) => a.Raw < 0 ? new(-a.Raw) : a;
    public static Fx Min(Fx a, Fx b) => a.Raw <= b.Raw ? a : b;
    public static Fx Max(Fx a, Fx b) => a.Raw >= b.Raw ? a : b;
    public static Fx Clamp(Fx v, Fx lo, Fx hi) => v < lo ? lo : v > hi ? hi : v;
    public static int Sign(Fx a) => a.Raw > 0 ? 1 : a.Raw < 0 ? -1 : 0;

    // Moves v toward 0 by amount without crossing it (friction / drag).
    public static Fx Approach(Fx v, Fx target, Fx amount) =>
        v < target ? Min(v + amount, target) : Max(v - amount, target);

    public static Fx Sqrt(Fx a) => a.Raw <= 0 ? Zero : new((int)ISqrt((long)a.Raw << FractionBits));

    public static long ISqrt(long n)
    {
        if (n <= 0) return 0;
        long x = (long)System.Math.Sqrt(n); // seed only; corrected below to the exact floor
        while (x * x > n) x--;
        while ((x + 1) * (x + 1) <= n) x++;
        return x;
    }

    public int CompareTo(Fx o) => Raw.CompareTo(o.Raw);
    public bool Equals(Fx o) => Raw == o.Raw;
    public override bool Equals(object? obj) => obj is Fx o && o.Raw == Raw;
    public override int GetHashCode() => Raw;
    public override string ToString() => ToFloat().ToString("0.###");
}

public struct V2 : IEquatable<V2>
{
    public Fx X, Y;
    public V2(Fx x, Fx y) { X = x; Y = y; }
    public static V2 Of(int x, int y) => new(Fx.FromInt(x), Fx.FromInt(y));
    public static readonly V2 Zero = new(Fx.Zero, Fx.Zero);

    public static V2 operator +(V2 a, V2 b) => new(a.X + b.X, a.Y + b.Y);
    public static V2 operator -(V2 a, V2 b) => new(a.X - b.X, a.Y - b.Y);
    public static V2 operator -(V2 a) => new(-a.X, -a.Y);
    public static V2 operator *(V2 a, Fx s) => new(a.X * s, a.Y * s);
    public static V2 operator /(V2 a, int s) => new(a.X / s, a.Y / s);

    public readonly Fx Dot(V2 b) => new((int)(((long)X.Raw * b.X.Raw + (long)Y.Raw * b.Y.Raw) >> Fx.FractionBits));

    // Length/compare work on 64-bit raw squares so long distances never overflow.
    public readonly long LenSqRaw => (long)X.Raw * X.Raw + (long)Y.Raw * Y.Raw;
    public readonly Fx Length => new((int)Fx.ISqrt(LenSqRaw));
    public readonly bool WithinRadius(Fx r) => LenSqRaw <= (long)r.Raw * r.Raw;

    public readonly V2 Normalized()
    {
        Fx len = Length;
        return len.Raw == 0 ? new V2(Fx.One, Fx.Zero) : new V2(X / len, Y / len);
    }

    // Rotation by a precomputed (cos, sin) pair -- the sim has no trig functions.
    public readonly V2 Rotate(Fx cos, Fx sin) => new(X * cos - Y * sin, X * sin + Y * cos);

    public readonly bool Equals(V2 o) => X == o.X && Y == o.Y;
    public override readonly bool Equals(object? obj) => obj is V2 o && Equals(o);
    public override readonly int GetHashCode() => HashCode.Combine(X.Raw, Y.Raw);
    public static bool operator ==(V2 a, V2 b) => a.Equals(b);
    public static bool operator !=(V2 a, V2 b) => !a.Equals(b);
    public override readonly string ToString() => $"({X}, {Y})";
}
