namespace ArcadeCore.Core;

public sealed class LockstepLoop
{
    public const uint HashInterval = NetConfig.HashInterval;

    public uint Tick { get; private set; }
    public uint RollingHash { get; private set; }
    public int LocalPlayerIndex { get; }

    public bool HasLocalInput => _localInputs.ContainsKey(Tick);
    public bool CanAdvance => HasLocalInput && _remoteInputs.ContainsKey(Tick);
    // The tick the next SubmitLocalInput is for. With an input delay it runs ahead of
    // Tick: the local input is scheduled (and sent) that many ticks early, so the
    // peer's copy has usually arrived by the time either side steps it.
    public uint NextLocalTick { get; private set; }

    private readonly Func<PlayerInput, PlayerInput, uint, byte[]> _step;
    private readonly Dictionary<uint, byte[]> _remoteInputs = new();
    private readonly Dictionary<uint, byte[]> _localInputs = new();

    public LockstepLoop(int localPlayerIndex, Func<PlayerInput, PlayerInput, uint, byte[]> step, uint startTick = 0)
    {
        LocalPlayerIndex = localPlayerIndex;
        _step = step ?? throw new ArgumentNullException(nameof(step));
        Tick = startTick;
        NextLocalTick = startTick;
    }

    // Schedules this payload for NextLocalTick; returns that tick (send it with it).
    public uint SubmitLocalInput(byte[] payload)
    {
        uint t = NextLocalTick++;
        _localInputs[t] = payload != null ? (byte[])payload.Clone() : Array.Empty<byte>();
        return t;
    }

    // Input delay: the first `ticks` ticks run on empty input for BOTH sides. Each
    // peer fills them itself (nothing is sent), so it's identical on both.
    public void Prefill(int ticks)
    {
        for (uint t = Tick; t < Tick + (uint)ticks; t++)
        {
            _localInputs[t] = Array.Empty<byte>();
            _remoteInputs[t] = Array.Empty<byte>();
        }
        NextLocalTick = System.Math.Max(NextLocalTick, Tick + (uint)ticks);
    }

    public void SubmitRemoteInput(uint remoteTick, byte[] payload) => _remoteInputs[remoteTick] = payload != null ? (byte[])payload.Clone() : Array.Empty<byte>();

    public uint Advance()
    {
        if (!CanAdvance)
            throw new InvalidOperationException($"cannot advance tick {Tick}: missing local or remote input");

        PlayerInput p0, p1;
        if (LocalPlayerIndex == 0)
        {
            p0 = new PlayerInput { PlayerIndex = 0, Tick = Tick, Payload = _localInputs[Tick] };
            p1 = new PlayerInput { PlayerIndex = 1, Tick = Tick, Payload = _remoteInputs[Tick] };
        }
        else
        {
            p0 = new PlayerInput { PlayerIndex = 0, Tick = Tick, Payload = _remoteInputs[Tick] };
            p1 = new PlayerInput { PlayerIndex = 1, Tick = Tick, Payload = _localInputs[Tick] };
        }

        byte[] digest = _step(p0, p1, Tick);
        if (digest != null && digest.Length > 0)
        {
            uint tickHash = Determinism.Hash(digest);
            byte[] combined = new byte[8];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(combined.AsSpan(0, 4), RollingHash);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(combined.AsSpan(4, 4), tickHash);
            RollingHash = Determinism.Hash(combined);
        }
        _localInputs.Remove(Tick);
        _remoteInputs.Remove(Tick);
        Tick++;
        return Tick;
    }

    public static bool IsHashTick(uint tick) => tick != 0 && tick % HashInterval == 0;
}
