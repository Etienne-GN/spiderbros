namespace SpiderCore;

public enum GameMode : byte
{
    Story,   // solo/co-op levels with lives, checkpoints and a (very cliché) plot
    Waves,   // survive endless enemy waves in an arena
    Versus,  // team vs team: people vs people, or people vs CPU spiders
    Parkour, // no enemies, beat the clock
}

// Everything both peers must agree on before tick 0. The host builds it, sends it in the
// lobby hello, and the guest adopts it verbatim -- so it has a byte encoding.
public sealed class MatchConfig
{
    public GameMode Mode = GameMode.Story;
    public int Humans = 1;          // 1 or 2 (spider 0 and 1)
    public int Bots;                // CPU spiders after the humans, Versus only
    public byte[] Teams = { 0, 1, 1, 1 }; // per spider slot; ignored outside Versus (everyone team 0)
    public int LevelIndex;          // index into the mode's level list
    public int RoundsToWin = 5;
    public uint Seed = 0x5EB1D;

    public int SpiderCount => System.Math.Clamp(Humans + Bots, 1, 4);

    public byte[] Encode()
    {
        var b = new byte[12];
        b[0] = (byte)Mode;
        b[1] = (byte)Humans;
        b[2] = (byte)Bots;
        b[3] = (byte)LevelIndex;
        b[4] = (byte)RoundsToWin;
        for (int i = 0; i < 4; i++) b[5 + i] = i < Teams.Length ? Teams[i] : (byte)0;
        b[9] = (byte)(Seed & 0xFF);
        b[10] = (byte)((Seed >> 8) & 0xFF);
        b[11] = (byte)((Seed >> 16) & 0xFF);
        return b;
    }

    public static MatchConfig? Decode(byte[]? b)
    {
        if (b == null || b.Length < 12) return null;
        return new MatchConfig
        {
            Mode = (GameMode)b[0],
            Humans = b[1],
            Bots = b[2],
            LevelIndex = b[3],
            RoundsToWin = b[4],
            Teams = new[] { b[5], b[6], b[7], b[8] },
            Seed = (uint)(b[9] | (b[10] << 8) | (b[11] << 16)),
        };
    }
}

// Tiny deterministic RNG (splitmix64) owned by the sim; never System.Random.
public sealed class Rng
{
    private ulong _s;
    public Rng(ulong seed) => _s = seed;
    public ulong State => _s;

    public uint Next()
    {
        _s += 0x9E3779B97F4A7C15UL;
        ulong z = _s;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return (uint)((z ^ (z >> 31)) >> 32);
    }

    public int Range(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(Next() % (uint)maxExclusive);
    public bool Chance(int percent) => Range(100) < percent;
}
