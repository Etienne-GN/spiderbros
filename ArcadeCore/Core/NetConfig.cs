namespace ArcadeCore.Core;

public static class NetConfig
{
    public const int DefaultPort = 4055;
    public const int MaxChannels = 2;
    public const int ChannelLobby = 0;
    public const int ChannelInput = 1;
    public const int MaxInputBytes = 64;
    public const uint HashInterval = 240;
    // Lockstep input delay: each side's input is scheduled this many ticks ahead
    // (5 = ~83 ms at 60 Hz), enough to hide a phone Wi-Fi round trip. With 0 every
    // tick waited a full round trip plus a frame, so LAN play crawled.
    public const int InputDelayTicks = 5;
    public const double TickSeconds = 1.0 / 60.0;
    public const int MaxCatchUpTicks = 4; // ticks stepped in one frame to catch up after a stall
    public const int ConnectTimeoutMs = 5000;
}

public enum NetError
{
    None,
    ConnectTimeout,
    ConnectRefused,
    HostLeft,
    OpponentDisconnected,
    Desync,
}
