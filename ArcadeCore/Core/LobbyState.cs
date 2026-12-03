namespace ArcadeCore.Core;

public sealed class LobbyState
{
    public string LocalGameName { get; }
    public string RemoteGameName { get; private set; } = "";
    public bool LocalReady { get; private set; }
    public bool RemoteReady { get; private set; }
    public bool GuestJoined { get; private set; }
    public bool BothReady => LocalReady && RemoteReady;
    public bool AwaitingReady => LocalReady || RemoteReady;

    // Selected character / color index; defaults to 0 so games that don't use
    // character select are unaffected.
    public byte LocalCharacter { get; set; }
    public byte RemoteCharacter { get; private set; }

    // Generalized handshake payload (Ice Hockey: team/lineup/speed/period, see
    // IceHockeyCore.LobbySettings; Excitebike: agreed race config, see
    // ExcitebikeCore.ExcitebikeLanSettings). Games that never set LocalSettings keep the
    // exact legacy single-character wire format from HelloPacket().
    public byte[] LocalSettings { get; set; } = Array.Empty<byte>();
    public byte[] RemoteSettings { get; private set; } = Array.Empty<byte>();

    public LobbyState(string localGameName) => LocalGameName = localGameName;

    public void SetLocalReady() => LocalReady = true;
    public void SetRemoteReady() => RemoteReady = true;

    public void OnRemoteHello(string gameName)
    {
        RemoteGameName = gameName;
        GuestJoined = true;
    }

    public void OnRemoteHelloWithCharacter(string gameName, byte character)
    {
        OnRemoteHello(gameName);
        RemoteCharacter = character;
    }

    public void OnRemoteHelloWithSettings(string gameName, byte[] settings)
    {
        OnRemoteHello(gameName);
        RemoteSettings = settings ?? Array.Empty<byte>();
    }

    public void OnRemoteHelloWithSettings(string gameName, byte character, byte[] settings)
    {
        OnRemoteHelloWithCharacter(gameName, character);
        RemoteSettings = settings ?? Array.Empty<byte>();
    }

    // Settings-carrying games get the generalized (character + settings) packet; everyone
    // else keeps the byte-identical legacy character packet so existing SMB1 peers and
    // tests are untouched.
    public byte[] HelloPacket() =>
        LocalSettings.Length > 0
            ? NetPackets.EncodeHelloWithSettings(LocalGameName, LocalCharacter, LocalSettings)
            : NetPackets.EncodeHelloWithCharacter(LocalGameName, LocalCharacter);
}
