namespace SpiderCore;

[Flags]
public enum Buttons : byte
{
    None  = 0,
    Left  = 1 << 0,
    Right = 1 << 1,
    Up    = 1 << 2,
    Down  = 1 << 3,
    Jump  = 1 << 4,
    Fire  = 1 << 5, // use weapon
    Web   = 1 << 6, // shoot / hold grapple web
    Throw = 1 << 7, // throw your weapon; hold with empty hands to call it back
}

// One player's input for one tick. Aim is a direction, not an angle: the view layer turns
// the mouse position or right stick into a vector quantized to [-127, 127] per axis, and
// the sim normalizes it with integer math -- no trig, so no float drift between machines.
public struct SpiderInput
{
    public Buttons Buttons;
    public sbyte AimX, AimY;

    public readonly bool Has(Buttons b) => (Buttons & b) != 0;

    public const int Size = 3;

    public readonly byte[] Encode() => new[] { (byte)Buttons, (byte)AimX, (byte)AimY };

    // Empty / short payloads (lockstep's prefilled delay ticks) decode as "no input, aim right".
    public static SpiderInput Decode(byte[]? data)
    {
        if (data == null || data.Length < Size) return new SpiderInput { AimX = 127 };
        return new SpiderInput { Buttons = (Buttons)data[0], AimX = (sbyte)data[1], AimY = (sbyte)data[2] };
    }

    public readonly V2 AimDir()
    {
        if (AimX == 0 && AimY == 0) return new V2(Fx.One, Fx.Zero);
        return new V2(new Fx(AimX << 8), new Fx(AimY << 8)).Normalized();
    }
}
