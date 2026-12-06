using System;
using LiteNetLib;
using LiteNetLib.Utils;

namespace SubnauticaTogether.Network;

/// <summary>
/// First networking milestone: host/client lobby transport.
/// The host counts as player one; at most two remote peers may join.
/// Game-state replication will be added in later milestones.
/// </summary>
internal sealed class LobbyNetwork : IDisposable
{
    private const int DefaultPort = 27015;
    private const string ConnectionKey = "SubnauticaTogether-v1";
    private const int MaximumPlayers = 3;

    private readonly EventBasedNetListener _listener;
    private NetManager? _manager;
    private bool _isHost;

    public event Action<string>? StatusChanged;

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

            request.AcceptIfKey(ConnectionKey);
        };

        _listener.PeerConnectedEvent += peer =>
        {
            SetStatus($"Connected: {peer.EndPoint} ({CurrentPlayerCount}/3)");
            if (_isHost)
            {
                var welcome = new NetDataWriter();
                welcome.Put("WELCOME");
                peer.Send(welcome, DeliveryMethod.ReliableOrdered);
                BroadcastPlayerCount();
            }
        };

        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            SetStatus($"Player left: {peer.EndPoint} ({CurrentPlayerCount}/3)");
            if (_isHost)
                BroadcastPlayerCount();
        };

        _listener.NetworkReceiveEvent += (peer, reader, deliveryMethod, channel) =>
        {
            // AutoRecycle is enabled on NetManager, so LiteNetLib recycles this reader.
            string message = reader.GetString(256);
            if (message.StartsWith("COUNT:", StringComparison.Ordinal))
                SetStatus($"Connected to host. {message.Substring(6)}/3 players.");
            else if (message == "WELCOME")
                SetStatus("Connected to host. Waiting for world synchronization.");
        };
    }

    private int CurrentPlayerCount => _isHost
        ? 1 + (_manager?.ConnectedPeersCount ?? 0)
        : (_manager?.ConnectedPeersCount ?? 0);

    public void StartHost()
    {
        Stop();
        _manager = new NetManager(_listener)
        {
            AutoRecycle = true,
            UpdateTime = 15
        };

        if (!_manager.Start(DefaultPort))
        {
            SetStatus($"Could not open UDP port {DefaultPort}.");
            return;
        }

        _isHost = true;
        SetStatus($"Room created. Share your IP; UDP port {DefaultPort}. (1/3)");
        Plugin.Log.LogInfo($"Lobby host started on UDP {DefaultPort}.");
    }

    public void StartClient(string address)
    {
        Stop();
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
        NetPeer? peer = _manager.Connect(address, DefaultPort, ConnectionKey);
        SetStatus(peer == null
            ? "Connection could not be started. Check the IP and port."
            : $"Connecting to {address}:{DefaultPort}...");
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
        SetStatus("Not connected");
    }

    private void BroadcastPlayerCount()
    {
        if (_manager == null)
            return;

        var writer = new NetDataWriter();
        writer.Put($"COUNT:{CurrentPlayerCount}");
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void SetStatus(string message)
    {
        StatusChanged?.Invoke(message);
        Plugin.Log?.LogInfo(message);
    }

    public void Dispose()
    {
        Stop();
    }
}
