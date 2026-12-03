using System;
using Godot;
using ArcadeCore.Core;

namespace SpiderBros;

public sealed class LockstepManager : IDisposable
{
    public enum Phase { Idle, Hosting, Joining, WaitingForGuest, WaitingForHost, AwaitingReady, Running, Finished }

    public Phase State { get; private set; } = Phase.Idle;
    public NetSession Session { get; }
    public LobbyState Lobby { get; }
    public LockstepLoop Loop { get; }
    public IGameScene Game { get; }
    public uint CurrentTick => Loop.Tick;

    public event Action? OnConnected;
    public event Action<uint>? OnTickAdvanced;
    public event Action<NetError>? OnFailed;
    public event Action? OnDesync;

    private (uint tick, uint hash)? _pendingRemoteHash;
    private double _inputClock;
    private bool _prefilled;

    public LockstepManager(IGameScene game, int localPlayerIndex)
    {
        Game = game;
        game.LocalPlayerIndex = localPlayerIndex;
        Session = new NetSession();
        Lobby = new LobbyState(game.GameId);
        Loop = new LockstepLoop(localPlayerIndex, game.StepSim);
        Session.ConnectedEvent += OnSessionConnected;
        Session.DisconnectedEvent += () => Fail(NetError.OpponentDisconnected);
        Session.PacketReceivedEvent += OnPacket;
    }

    public Error StartHost(int port)
    {
        State = Phase.Hosting;
        Error err = Session.StartHost(port);
        if (err == Error.Ok) State = Phase.WaitingForGuest;
        return err;
    }

    public Error StartGuest(string hostIp, int port)
    {
        State = Phase.Joining;
        Error err = Session.StartGuest(hostIp, port);
        if (err == Error.Ok) State = Phase.WaitingForHost;
        return err;
    }

    // Real playtest report ("host hit ready, the client hit join, and nothing happens"):
    // NetSession.Send is a silent no-op until a peer actually exists (`if (_peer == null)
    // return`) -- pressing Ready before the guest has connected (a completely reasonable thing
    // to do while waiting) sent this packet into the void with no error, no retry, and no way
    // for the guest to ever find out the host was ready. The host's own Lobby.LocalReady still
    // flipped true locally, so MaybeStart() looked fine from the host's side once the guest's
    // own Ready eventually arrived -- but the guest's Lobby.RemoteReady never got set, so
    // Lobby.BothReady could never become true there, permanently hanging just the guest.
    // Only send immediately if a peer already exists; otherwise OnSessionConnected below sends
    // it the moment one does, so the ready state is never silently lost regardless of press order.
    public void SetReady()
    {
        Lobby.SetLocalReady();
        if (Session.IsConnected) Session.Send(NetSession.ChannelLobby, NetPackets.EncodeReady());
        MaybeStart();
    }

    // For games whose players pick their settings after connecting (Ice Hockey: connect
    // first, then team/lineup): re-send the hello with the new payload. The receiver's
    // HandleLobbyPacket just overwrites RemoteSettings, and the lobby channel is reliable
    // and ordered, so a SetReady() right after this always arrives behind the settings.
    public void UpdateLocalSettings(byte[] settings)
    {
        Lobby.LocalSettings = settings;
        if (Session.IsConnected) Session.Send(NetSession.ChannelLobby, Lobby.HelloPacket());
    }

    public void Update(double delta)
    {
        Session.Poll();
        if (State != Phase.Running) return;

        // Sample local input on a fixed 60 Hz clock (not once per render frame -- a
        // 90/120 Hz phone would otherwise outpace a 60 Hz one), scheduled
        // InputDelayTicks ahead and sent at once. Each input is sampled exactly once
        // and never replaced: the peer may already have stepped with it.
        _inputClock = System.Math.Min(_inputClock + delta, 0.25);
        bool sent = false;
        while (_inputClock >= NetConfig.TickSeconds && Loop.NextLocalTick < Loop.Tick + NetConfig.InputDelayTicks)
        {
            byte[] payload = Game.SerializeLocalInput();
            uint forTick = Loop.SubmitLocalInput(payload);
            Session.Send(NetSession.ChannelInput, NetPackets.EncodeInput(forTick, payload));
            _inputClock -= NetConfig.TickSeconds;
            sent = true;
        }
        // Buffer full = waiting on the peer: don't bank the time and burst later.
        if (_inputClock > NetConfig.TickSeconds) _inputClock = NetConfig.TickSeconds;
        if (sent) Session.Flush();

        // Step every tick both inputs are in for (a few at most per frame, so a
        // stall is caught up quickly but without a visible lurch).
        for (int n = 0; n < NetConfig.MaxCatchUpTicks && Loop.CanAdvance; n++)
        {
            uint advancedTick = Loop.Advance();
            OnTickAdvanced?.Invoke(advancedTick);
            if (LockstepLoop.IsHashTick(advancedTick))
            {
                Session.Send(NetSession.ChannelLobby, NetPackets.EncodeStateHash(advancedTick, Loop.RollingHash));
                Session.Flush();
                if (_pendingRemoteHash is var (remoteTick, remoteHash) && remoteTick == advancedTick)
                {
                    if (Loop.RollingHash != remoteHash) TriggerDesync();
                    _pendingRemoteHash = null;
                }
            }
        }
    }

    private void OnSessionConnected()
    {
        Session.Send(NetSession.ChannelLobby, Lobby.HelloPacket());
        // See SetReady's own comment: a peer now genuinely exists, so if Ready was pressed
        // before this connection completed, send the notification that would otherwise have
        // been silently dropped -- otherwise pressing Ready first is a permanent hang for
        // whichever side connects second.
        if (Lobby.LocalReady) Session.Send(NetSession.ChannelLobby, NetPackets.EncodeReady());
        OnConnected?.Invoke();
    }

    private void OnPacket(int channel, byte[] data)
    {
        if (channel == NetSession.ChannelLobby) HandleLobbyPacket(data);
        else if (channel == NetSession.ChannelInput) HandleInputPacket(data);
    }

    private void HandleLobbyPacket(byte[] data)
    {
        // Settings-aware reader first: it accepts every Hello generation (settings, then
        // character-only, then plain) and degrades older packets to empty settings, so one
        // branch covers legacy peers too -- LobbyState.HelloPacket() only ever emits the
        // legacy character packet or this settings format, never the older no-character
        // settings format (that one's kept for its own direct unit tests only).
        if (NetPackets.TryDecodeHelloWithSettings(data, out string gameName, out byte character, out byte[] settings))
        {
            Lobby.OnRemoteHelloWithSettings(gameName, character, settings);
            MaybeStart();
        }
        else if (NetPackets.IsReady(data))
        {
            Lobby.SetRemoteReady();
            MaybeStart();
        }
        else if (NetPackets.TryDecodeStateHash(data, out uint tick, out uint hash))
        {
            _pendingRemoteHash = (tick, hash);
        }
    }

    private void HandleInputPacket(byte[] data)
    {
        if (NetPackets.TryDecodeInput(data, out uint tick, out byte[] payload))
            Loop.SubmitRemoteInput(tick, payload);
    }

    private void MaybeStart()
    {
        if (Lobby.BothReady)
        {
            State = Phase.Running;
            if (!_prefilled) { Loop.Prefill(NetConfig.InputDelayTicks); _prefilled = true; }
        }
        else if (Lobby.AwaitingReady && State != Phase.Running)
            State = Phase.AwaitingReady;
    }

    private void TriggerDesync()
    {
        OnDesync?.Invoke();
        Fail(NetError.Desync);
    }

    private void Fail(NetError error)
    {
        State = Phase.Finished;
        Session.Dispose();
        OnFailed?.Invoke(error);
    }

    public void Dispose()
    {
        Session.Dispose();
    }
}
