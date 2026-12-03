using System;
using Godot;
using ArcadeCore.Core;

namespace SpiderBros;

public enum NetRole { None, Host, Guest }

public sealed class NetSession : IDisposable
{
    public const int ChannelLobby = NetConfig.ChannelLobby;
    public const int ChannelInput = NetConfig.ChannelInput;

    public NetRole Role { get; private set; } = NetRole.None;
    public bool IsConnected { get; private set; }

    public event Action? ConnectedEvent;
    public event Action? DisconnectedEvent;
    public event Action<int, byte[]>? PacketReceivedEvent;

    private readonly ENetConnection _connection = new();
    private ENetPacketPeer? _peer;

    public Error StartHost(int port)
    {
        // "*" = every interface (Godot's own wildcard, IPv4 + IPv6). "0.0.0.0" made
        // ENet's dual-stack socket fail on Android with CantCreate; desktops let it pass.
        Error err = _connection.CreateHostBound("*", port, 1, NetConfig.MaxChannels);
        if (err != Error.Ok)
        {
            GD.PrintErr($"StartHost failed: {err}");
            return err;
        }
        Role = NetRole.Host;
        return Error.Ok;
    }

    public Error StartGuest(string ip, int port)
    {
        Error err = _connection.CreateHost(1, NetConfig.MaxChannels);
        if (err != Error.Ok)
        {
            GD.PrintErr($"StartGuest failed: {err}");
            return err;
        }
        _peer = _connection.ConnectToHost(ip, port, NetConfig.MaxChannels);
        if (_peer == null)
        {
            GD.PrintErr("ConnectToHost returned null");
            return Error.Failed;
        }
        _peer.SetTimeout(NetConfig.ConnectTimeoutMs, NetConfig.ConnectTimeoutMs, NetConfig.ConnectTimeoutMs);
        Role = NetRole.Guest;
        return Error.Ok;
    }

    public void Send(int channel, byte[] data)
    {
        if (_peer == null) return;
        // ENetPacketPeer flags, not MultiplayerPeer.TransferMode: 2 here is FlagUnsequenced
        // (unreliable), which silently dropped hellos/readies/inputs over Wi-Fi.
        _peer.Send(channel, data, (int)ENetPacketPeer.FlagReliable);
    }

    // ENet only puts queued packets on the wire when the host is serviced; Poll does
    // that at the START of the next frame, so without this every input left a frame late.
    public void Flush() => _connection.Flush();

    public void Poll()
    {
        while (true)
        {
            var ev = _connection.Service(0);
            if (ev == null || ev.Count == 0) break;
            var type = (ENetConnection.EventType)ev[0].AsInt32();
            if (type == ENetConnection.EventType.None) break;
            switch (type)
            {
                case ENetConnection.EventType.Connect:
                    _peer = ev[1].As<ENetPacketPeer>();
                    IsConnected = true;
                    ConnectedEvent?.Invoke();
                    break;
                case ENetConnection.EventType.Disconnect:
                    IsConnected = false;
                    _peer = null;
                    DisconnectedEvent?.Invoke();
                    break;
                case ENetConnection.EventType.Receive:
                    var peer = ev[1].As<ENetPacketPeer>();
                    int channel = ev[3].AsInt32();
                    byte[] packetData = peer.GetPacket();
                    PacketReceivedEvent?.Invoke(channel, packetData);
                    break;
            }
        }
    }

    public void Dispose()
    {
        _connection.Destroy();
    }
}
