namespace ArcadeCore.Core;

public sealed class Determinism
{
    private readonly ulong _seed;
    private ulong _state;

    public Determinism(ulong seed)
    {
        _seed = seed;
        _state = seed;
    }

    public void Reset() => _state = _seed;

    public uint NextUInt()
    {
        _state += 0x9E3779B97F4A7C15UL;
        ulong z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return (uint)((z ^ (z >> 31)) >> 32);
    }

    public uint NextUInt(uint maxExclusive) => maxExclusive == 0 ? 0u : NextUInt() % maxExclusive;

    public double NextDouble01() => NextUInt() / (double)uint.MaxValue;

    public static uint Hash(byte[] data)
    {
        uint hash = 2166136261u;
        foreach (byte b in data)
        {
            hash ^= b;
            hash *= 16777619u;
        }
        return hash;
    }
}
