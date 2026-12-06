using System;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using LiteNetLib.Utils;

namespace SubnauticaTogether.Network;

/// <summary>
/// Platform-independent lobby transport and lightweight player pose relay.
/// The host counts as player one; at most two remote peers may join.
/// </summary>
public sealed class LobbyNetwork : IDisposable
{
    private const int DefaultPort = 27015;
    private const int MaximumPlayers = 3;

    private const byte PacketWelcome = 1;
    private const byte PacketPlayerCount = 2;
    private const byte PacketClientPose = 3;
    private const byte PacketHostPose = 4;
    private const byte PacketPlayerLeft = 5;

    private readonly EventBasedNetListener _listener;
    private NetManager? _manager;
    private bool _isHost;

    public string RoomCode { get; private set; } = string.Empty;

    public event Action<string>? StatusChanged;
    public event Action<int, float, float, float, float>? RemotePoseReceived;
    public event Action<int>? RemotePlayerLeft;

    public LobbyNetwork()
    {
        _listener = new EventBasedNetListener();
        _listener.ConnectionRequestEvent += request =>
        {
            if (!_isHost || _manager == null)
            {
                request.Reject();
                return;
            }

            if (_manager.ConnectedPeersCount >= MaximumPlayers - 1)
            {
                request.Reject();
                SetStatus("Room is full (3 players maximum).");
                return;
            }

            request.AcceptIfKey(RoomCode);
        };

        _listener.PeerConnectedEvent += peer =>
        {
            SetStatus($"Connected: {peer} ({CurrentPlayerCount}/3)");
            if (_isHost)
            {
                var welcome = new NetDataWriter();
                welcome.Put(PacketWelcome);
                peer.Send(welcome, DeliveryMethod.ReliableOrdered);
                BroadcastPlayerCount();
            }
        };

        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            SetStatus($"Player left: {peer} ({CurrentPlayerCount}/3)");
            if (_isHost)
            {
                BroadcastPlayerLeft(peer.Id);
                BroadcastPlayerCount();
            }
        };

        _listener.NetworkReceiveEvent += (peer, reader, channel, deliveryMethod) =>
        {
            try
            {
                byte packetType = reader.GetByte();
                switch (packetType)
                {
                    case PacketWelcome:
                        if (!_isHost)
                            SetStatus("Connected to host. Waiting for player data.");
                        break;

                    case PacketPlayerCount:
                        if (!_isHost)
                            SetStatus($"Connected to host. {reader.GetInt()}/3 players.");
                        break;

                    case PacketClientPose:
                        if (_isHost)
                        {
                            float x = reader.GetFloat();
                            float y = reader.GetFloat();
                            float z = reader.GetFloat();
                            float yaw = reader.GetFloat();
                            RemotePoseReceived?.Invoke(peer.Id, x, y, z, yaw);
                            BroadcastRemotePose(peer.Id, x, y, z, yaw, peer);
                        }
                        break;

                    case PacketHostPose:
                        if (!_isHost)
                        {
                            int playerId = reader.GetInt();
                            float x = reader.GetFloat();
                            float y = reader.GetFloat();
                            float z = reader.GetFloat();
                            float yaw = reader.GetFloat();
                            RemotePoseReceived?.Invoke(playerId, x, y, z, yaw);
                        }
                        break;

                    case PacketPlayerLeft:
                        if (!_isHost)
                            RemotePlayerLeft?.Invoke(reader.GetInt());
                        break;
                }
            }
            catch (Exception exception)
            {
                SetStatus($"Ignored malformed network packet: {exception.GetType().Name}");
            }
        };
    }

    private int CurrentPlayerCount => _isHost
        ? 1 + (_manager?.ConnectedPeersCount ?? 0)
        : (_manager?.ConnectedPeersCount ?? 0);

    public bool StartHost(string bindAddress)
    {
        Stop();

        if (!IPAddress.TryParse(bindAddress, out IPAddress? localAddress) ||
            localAddress.AddressFamily != AddressFamily.InterNetwork)
        {
            SetStatus("Select a valid local IPv4 address.");
            return false;
        }

        _manager = new NetManager(_listener)
        {
            AutoRecycle = true,
            UpdateTime = 15,
            IPv6Enabled = false
        };

        if (!_manager.Start(localAddress, IPAddress.IPv6Any, DefaultPort))
        {
            _manager = null;
            SetStatus($"Could not host on {localAddress}:{DefaultPort}. Refresh the IP list and choose an active adapter.");
            return false;
        }

        _isHost = true;
        RoomCode = Guid.NewGuid().ToString("N").Substring(0, 8);
        SetStatus($"Room created on {localAddress}:{DefaultPort}. Share this IP and room code. (1/3)");
        return true;
    }

    public void StartClient(string address, string roomCode)
    {
        Stop();
        roomCode = (roomCode ?? string.Empty).Trim().ToLowerInvariant();
        if (roomCode.Length != 8 || !IsHexCode(roomCode))
        {
            SetStatus("Enter the 8-character room code from the host.");
            return;
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            SetStatus("Enter the host IP address.");
            return;
        }

        _manager = new NetManager(_listener)
        {
            AutoRecycle = true,
            UpdateTime = 15
        };

        if (!_manager.Start())
        {
            SetStatus("Could not start the network client.");
            return;
        }

        _isHost = false;
        RoomCode = roomCode;
        NetPeer? peer = _manager.Connect(address, DefaultPort, roomCode);
        SetStatus(peer == null
            ? "Connection could not be started. Check the IP and port."
            : $"Connecting to {address}:{DefaultPort}...");
    }

    /// <summary>Send the local player's position to the room at the caller's chosen rate.</summary>
    public void SendLocalPose(float x, float y, float z, float yaw)
    {
        if (_manager == null || _manager.ConnectedPeersCount == 0)
            return;

        var writer = new NetDataWriter();
        if (_isHost)
        {
            writer.Put(PacketHostPose);
            writer.Put(-1); // -1 is the host's stable room-local identity.
            writer.Put(x);
            writer.Put(y);
            writer.Put(z);
            writer.Put(yaw);

            foreach (NetPeer peer in _manager.ConnectedPeerList)
                peer.Send(writer, DeliveryMethod.Sequenced);
        }
        else
        {
            writer.Put(PacketClientPose);
            writer.Put(x);
            writer.Put(y);
            writer.Put(z);
            writer.Put(yaw);

            foreach (NetPeer peer in _manager.ConnectedPeerList)
                peer.Send(writer, DeliveryMethod.Sequenced);
        }
    }

    private void BroadcastRemotePose(int playerId, float x, float y, float z, float yaw, NetPeer source)
    {
        if (_manager == null)
            return;

        var writer = new NetDataWriter();
        writer.Put(PacketHostPose);
        writer.Put(playerId);
        writer.Put(x);
        writer.Put(y);
        writer.Put(z);
        writer.Put(yaw);

        foreach (NetPeer peer in _manager.ConnectedPeerList)
        {
            if (peer.Id != source.Id)
                peer.Send(writer, DeliveryMethod.Sequenced);
        }
    }

    private void BroadcastPlayerLeft(int playerId)
    {
        if (_manager == null)
            return;

        var writer = new NetDataWriter();
        writer.Put(PacketPlayerLeft);
        writer.Put(playerId);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private static bool IsHexCode(string value)
    {
        foreach (char character in value)
        {
            if (!Uri.IsHexDigit(character))
                return false;
        }

        return true;
    }

    public void PollEvents()
    {
        _manager?.PollEvents();
    }

    public void Stop()
    {
        _manager?.Stop();
        _manager = null;
        _isHost = false;
        RoomCode = string.Empty;
        SetStatus("Not connected");
    }

    private void BroadcastPlayerCount()
    {
        if (_manager == null)
            return;

        var writer = new NetDataWriter();
        writer.Put(PacketPlayerCount);
        writer.Put(CurrentPlayerCount);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void SetStatus(string message)
    {
        StatusChanged?.Invoke(message);
    }

    public void Dispose()
    {
        Stop();
    }
}
