using System.Buffers.Binary;
using System.Text;

namespace ArcadeCore.Core;

public enum PacketType : byte
{
    Hello = 0,
    Ready = 1,
    Input = 2,
    Ping = 3,
    Pong = 4,
    StateHash = 5,
}

public static class NetPackets
{
    public static byte[] EncodeHello(string gameName)
    {
        if (gameName.Length > byte.MaxValue)
            throw new ArgumentException($"game name exceeds {byte.MaxValue} bytes");
        byte[] nameBytes = Encoding.UTF8.GetBytes(gameName);
        byte[] data = new byte[2 + nameBytes.Length];
        data[0] = (byte)PacketType.Hello;
        data[1] = (byte)nameBytes.Length;
        nameBytes.CopyTo(data, 2);
        return data;
    }

    // The discard is explicitly typed `byte` because once the (out string, out byte[])
    // settings overload below exists, an untyped `out _` here matches BOTH three-arg
    // overloads (discards don't participate in betterness) and fails with CS0121.
    public static bool TryDecodeHello(byte[] data, out string gameName) =>
        TryDecodeHello(data, out gameName, out byte _);

    // Character byte appended after the name: [type][len][name...][char]. Backward
    // compatible both ways -- a legacy (no-character) packet is shorter, so `character`
    // just defaults to 0 (Mario); the 2-arg overload above ignores the trailing byte
    // entirely, so old callers reading a new-format packet are unaffected.
    public static byte[] EncodeHelloWithCharacter(string gameName, byte character)
    {
        if (gameName.Length > byte.MaxValue)
            throw new ArgumentException($"game name exceeds {byte.MaxValue} bytes");
        byte[] nameBytes = Encoding.UTF8.GetBytes(gameName);
        byte[] data = new byte[3 + nameBytes.Length];
        data[0] = (byte)PacketType.Hello;
        data[1] = (byte)nameBytes.Length;
        nameBytes.CopyTo(data, 2);
        data[2 + nameBytes.Length] = character;
        return data;
    }

    public static bool TryDecodeHello(byte[] data, out string gameName, out byte character)
    {
        gameName = "";
        character = 0;
        if (data.Length < 2 || data[0] != (byte)PacketType.Hello) return false;
        int len = data[1];
        if (len > data.Length - 2) return false;
        gameName = Encoding.UTF8.GetString(data, 2, len);
        if (data.Length >= 3 + len) character = data[2 + len];
        return true;
    }

    // Generalized handshake: [type][len][name...][settingsLen][settings...]. A 0-length
    // settings section decodes as empty on this side and still reads fine through the
    // legacy decoders above (name is position-independent; trailing bytes are ignored
    // by the 2-arg overload), so old callers are never broken by new packets.
    //
    // Kept for its own direct unit tests (icehockey's HelloWithSettingsTests). Production
    // wire traffic uses the 3-arg EncodeHelloWithSettings(gameName, character, settings)
    // below instead -- see LobbyState.HelloPacket().
    public static byte[] EncodeHelloWithSettings(string gameName, byte[] settings)
    {
        if (gameName.Length > byte.MaxValue)
            throw new ArgumentException($"game name exceeds {byte.MaxValue} bytes");
        if (settings.Length > byte.MaxValue)
            throw new ArgumentException($"settings exceed {byte.MaxValue} bytes");
        byte[] nameBytes = Encoding.UTF8.GetBytes(gameName);
        byte[] data = new byte[3 + nameBytes.Length + settings.Length];
        data[0] = (byte)PacketType.Hello;
        data[1] = (byte)nameBytes.Length;
        nameBytes.CopyTo(data, 2);
        data[2 + nameBytes.Length] = (byte)settings.Length;
        settings.CopyTo(data, 3 + nameBytes.Length);
        return data;
    }

    // Overload-resolution note: this differs from the (out string, out byte) overload
    // above only in the last out parameter's type. That is legal C#, and every call
    // site in the repo passes explicitly typed out variables (`out byte[] decoded` /
    // `out byte ch`) or a typed discard, which makes exactly one candidate applicable.
    // Only an UNTYPED discard in the third position would be ambiguous (CS0121), so the
    // 2-arg delegation types its discard. Kept under the same name -- rather than a
    // separate TryDecodeHelloWithSettings -- because the brief's test bodies call it
    // verbatim as TryDecodeHello.
    public static bool TryDecodeHello(byte[] data, out string gameName, out byte[] settings)
    {
        settings = Array.Empty<byte>();
        if (!TryDecodeHello(data, out gameName, out byte _)) return false;
        int len = data[1];
        int trailing = data.Length - (2 + len);
        // Legacy packet: nothing after the name -> no settings section at all.
        if (trailing < 1) return true;
        int settingsLen = data[2 + len];
        if (settingsLen == 0) return true;
        // A declared count exceeding the bytes actually present is not a well-formed
        // settings hello -- report failure so callers can fall back to the legacy
        // single-character decode (e.g. an SMB1 packet whose trailing byte is the
        // character value 1+, which would otherwise be misread as a settings count
        // and silently drop the character).
        if (settingsLen > trailing - 1) return false;
        settings = data[(3 + len)..(3 + len + settingsLen)];
        return true;
    }

    // Settings blob appended after the character byte:
    // [type][len][name...][char][settingsLen:u32le][settings...]. Third rung of the same
    // backward-compatible ladder -- a character-only or plain packet is shorter, so
    // `settings` just defaults to empty; and because this reader never demands the tail,
    // new-format packets still decode through both older TryDecodeHello overloads unchanged.
    //
    // This is the format LobbyState.HelloPacket() actually sends once LocalSettings is
    // non-empty -- see its comment.
    public static byte[] EncodeHelloWithSettings(string gameName, byte character, byte[] settings)
    {
        if (gameName.Length > byte.MaxValue)
            throw new ArgumentException($"game name exceeds {byte.MaxValue} bytes");
        settings ??= Array.Empty<byte>();
        byte[] nameBytes = Encoding.UTF8.GetBytes(gameName);
        byte[] data = new byte[3 + nameBytes.Length + 4 + settings.Length];
        data[0] = (byte)PacketType.Hello;
        data[1] = (byte)nameBytes.Length;
        nameBytes.CopyTo(data, 2);
        data[2 + nameBytes.Length] = character;
        BinaryPrimitives.WriteUInt32LittleEndian(
            data.AsSpan(3 + nameBytes.Length, 4), (uint)settings.Length);
        settings.CopyTo(data, 3 + nameBytes.Length + 4);
        return data;
    }

    public static bool TryDecodeHelloWithSettings(byte[] data, out string gameName, out byte character, out byte[] settings)
    {
        gameName = "";
        character = 0;
        settings = Array.Empty<byte>();
        if (!TryDecodeHello(data, out gameName, out character)) return false;
        int nameLen = data[1];
        int settingsLenOfs = 3 + nameLen;
        if (data.Length < settingsLenOfs + 4) return true; // legacy: no settings section at all
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(settingsLenOfs, 4));
        int ofs = settingsLenOfs + 4;
        if (ofs + len > data.Length) return true; // malformed/truncated tail degrades to empty
        settings = data[ofs..(ofs + (int)len)];
        return true;
    }

    public static byte[] EncodeReady() => new[] { (byte)PacketType.Ready };

    public static bool IsReady(byte[] data) => data.Length == 1 && data[0] == (byte)PacketType.Ready;

    public static byte[] EncodeInput(uint tick, byte[] payload)
    {
        if (payload.Length > NetConfig.MaxInputBytes)
            throw new ArgumentException($"input payload exceeds {NetConfig.MaxInputBytes} bytes");
        byte[] data = new byte[9 + payload.Length];
        data[0] = (byte)PacketType.Input;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1, 4), tick);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5, 4), (uint)payload.Length);
        payload.CopyTo(data, 9);
        return data;
    }

    public static bool TryDecodeInput(byte[] data, out uint tick, out byte[] payload)
    {
        tick = 0;
        payload = Array.Empty<byte>();
        if (data.Length < 9 || data[0] != (byte)PacketType.Input) return false;
        tick = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(1, 4));
        int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(5, 4));
        if (len < 0 || len > NetConfig.MaxInputBytes || 9 + len > data.Length) return false;
        payload = data[9..(9 + len)];
        return true;
    }

    public static byte[] EncodeStateHash(uint tick, uint hash)
    {
        byte[] data = new byte[9];
        data[0] = (byte)PacketType.StateHash;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1, 4), tick);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(5, 4), hash);
        return data;
    }

    public static bool TryDecodeStateHash(byte[] data, out uint tick, out uint hash)
    {
        tick = 0;
        hash = 0;
        if (data.Length != 9 || data[0] != (byte)PacketType.StateHash) return false;
        tick = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(1, 4));
        hash = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(5, 4));
        return true;
    }
}
