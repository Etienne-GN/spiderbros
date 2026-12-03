namespace ArcadeCore.Core;

public struct PlayerInput
{
    public int PlayerIndex;
    public uint Tick;
    public byte[] Payload;

    public readonly bool IsEmpty => Payload == null || Payload.Length == 0;

    public static PlayerInput Empty(int playerIndex, uint tick) =>
        new() { PlayerIndex = playerIndex, Tick = tick, Payload = System.Array.Empty<byte>() };
}
