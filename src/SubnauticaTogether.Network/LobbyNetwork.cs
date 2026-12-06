using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using LiteNetLib.Utils;

namespace SubnauticaTogether.Network;

/// <summary>
/// Direct-IP lobby transport. The host relays player poses and publishes a
/// host-authoritative snapshot of beacon markers and creature sightings.
/// </summary>
public sealed class LobbyNetwork : IDisposable
{
    private const int DefaultPort = 27015;
    private const int MaximumPlayers = 3;
    private const int MaximumWorldObjects = 256;

    private const byte PacketWelcome = 1;
    private const byte PacketPlayerCount = 2;
    private const byte PacketClientPose = 3;
    private const byte PacketHostPose = 4;
    private const byte PacketPlayerLeft = 5;
    private const byte PacketClientMapMarkers = 6;
    private const byte PacketWorldSnapshot = 7;
    private const byte PacketClientEntityInteraction = 8;
    private const byte PacketHostEntityState = 9;
    private const byte PacketClientInventoryAction = 10;
    private const byte PacketPrivateInventorySnapshot = 11;
    private const byte PacketClientPickupRequest = 12;
    private const byte PacketHostPickupResult = 13;
    private const byte PacketClientAnimation = 14;
    private const byte PacketHostAnimation = 15;
    private const byte PacketClientPickupCommit = 17;
    private const byte PacketHostPickupCommitted = 18;
    private const byte PacketClientInventorySnapshot = 16;
    private const byte PacketClientAnimationTrigger = 19;
    private const byte PacketHostAnimationTrigger = 20;
    private const byte PacketClientWorldDrop = 21;
    private const int MaximumReplicatedEntities = 2048;

    private readonly EventBasedNetListener _listener;
    private readonly Dictionary<int, List<WorldObjectSnapshot>> _remoteWorldSightings =
        new Dictionary<int, List<WorldObjectSnapshot>>();
    private readonly Dictionary<ulong, ReplicatedEntityState> _authoritativeEntities =
        new Dictionary<ulong, ReplicatedEntityState>();
    private readonly Dictionary<int, PlayerInventorySnapshot> _playerInventories = new Dictionary<int, PlayerInventorySnapshot>();
    private readonly Dictionary<int, PlayerInventorySnapshot> _clientReportedInventories = new Dictionary<int, PlayerInventorySnapshot>();
    private readonly Dictionary<int, int> _pendingInventoryReservations = new Dictionary<int, int>();
    private readonly Dictionary<int, PlayerAnimationSnapshot> _peerAnimationSnapshots = new Dictionary<int, PlayerAnimationSnapshot>();
    private readonly Dictionary<int, uint> _receivedAnimationSequences = new Dictionary<int, uint>();
    private PlayerAnimationSnapshot? _hostAnimationSnapshot;
    private readonly Dictionary<ulong, PickupClaim> _pendingPickupClaims =
        new Dictionary<ulong, PickupClaim>();
    private readonly Dictionary<int, ulong> _lastPickupRequestIds = new Dictionary<int, ulong>();
    private readonly Dictionary<int, ulong> _lastWorldDropRequestIds = new Dictionary<int, ulong>();
    private NetManager? _manager;
    private bool _isHost;

    public string RoomCode { get; private set; } = string.Empty;
    public bool IsHost => _isHost;
    public bool IsConnected => _manager != null && _manager.ConnectedPeersCount > 0;
    public event Action<string>? StatusChanged;
    public event Action<int, float, float, float, float>? RemotePoseReceived;
    public event Action<int, float, float, float, float, float, float, float>? RemotePlayerMotionReceived;
    public event Action<int>? RemotePlayerLeft;
    public event Action? ConnectionLost;
    public event Action<IReadOnlyList<WorldObjectSnapshot>>? WorldSnapshotReceived;
    public event Action<int, IReadOnlyList<WorldObjectSnapshot>>? ClientWorldSightingsReceived;
    public event Action<ReplicatedEntityState>? EntityStateReceived;
    public event Action<int, EntityInteractionRequest>? EntityInteractionRequested;
    public event Action<int, InventoryActionRequest>? InventoryActionRequested;
    public event Action<PlayerInventorySnapshot>? PrivateInventorySnapshotReceived;
    public event Action<int, PlayerInventorySnapshot>? RemotePrivateInventorySnapshotReceived;
    public event Action<int, PlayerAnimationSnapshot>? RemoteAnimationReceived;
    public event Action<int, PlayerAnimationTriggerEvent>? RemoteAnimationTriggerReceived;
    public event Action<int, WorldPickupRequest>? WorldPickupRequested;
    public event Action<WorldPickupResult>? WorldPickupResultReceived;
    public event Action<int, WorldPickupRequest, bool>? WorldPickupCommitted;
    public event Action<int, WorldDropRequest>? WorldDropRequested;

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
                SendEntitySnapshotToPeer(peer);
                SendPrivateInventorySnapshotToPeer(peer);
                SendAnimationSnapshotsToPeer(peer);
            }
        };

        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            _remoteWorldSightings.Remove(peer.Id);
            _playerInventories.Remove(peer.Id);
            _clientReportedInventories.Remove(peer.Id);
            _pendingInventoryReservations.Remove(peer.Id);
            _peerAnimationSnapshots.Remove(peer.Id);
            _lastPickupRequestIds.Remove(peer.Id);
            _lastWorldDropRequestIds.Remove(peer.Id);
            var abandonedClaims = new List<ulong>();
            foreach (KeyValuePair<ulong, PickupClaim> claim in _pendingPickupClaims)
                if (claim.Value.PeerId == peer.Id) abandonedClaims.Add(claim.Key);
            foreach (ulong networkId in abandonedClaims) _pendingPickupClaims.Remove(networkId);
            SetStatus($"Player left: {peer} ({CurrentPlayerCount}/3)");
            if (_isHost)
            {
                RemotePlayerLeft?.Invoke(peer.Id);
                BroadcastPlayerLeft(peer.Id);
                BroadcastPlayerCount();
            }
            else
            {
                ConnectionLost?.Invoke();
                SetStatus("Disconnected from host.");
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
                            float vx = reader.GetFloat(); float vy = reader.GetFloat(); float vz = reader.GetFloat();
                            if (!IsValidPose(x, y, z, yaw, vx, vy, vz))
                            {
                                SetStatus($"Ignored invalid pose packet from peer {peer.Id}.");
                                break;
                            }
                            RemotePoseReceived?.Invoke(peer.Id, x, y, z, yaw);
                            RemotePlayerMotionReceived?.Invoke(peer.Id, x, y, z, yaw, vx, vy, vz);
                            BroadcastRemotePose(peer.Id, x, y, z, yaw, vx, vy, vz, peer);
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
                            float vx = reader.GetFloat(); float vy = reader.GetFloat(); float vz = reader.GetFloat();
                            if (!IsValidPose(x, y, z, yaw, vx, vy, vz))
                            {
                                SetStatus($"Ignored invalid host pose packet for player {playerId}.");
                                break;
                            }
                            RemotePoseReceived?.Invoke(playerId, x, y, z, yaw);
                            RemotePlayerMotionReceived?.Invoke(playerId, x, y, z, yaw, vx, vy, vz);
                        }
                        break;

                    case PacketPlayerLeft:
                        if (!_isHost)
                            RemotePlayerLeft?.Invoke(reader.GetInt());
                        break;

                    case PacketClientMapMarkers:
                        if (_isHost)
                        {
                            List<WorldObjectSnapshot> markers = ReadWorldObjects(reader);
                            for (int i = 0; i < markers.Count; i++)
                            {
                                markers[i].OwnerId = peer.Id;
                                if (markers[i].Kind != WorldObjectKind.Beacon && markers[i].Kind != WorldObjectKind.Creature)
                                    markers.RemoveAt(i--);
                            }
                            _remoteWorldSightings[peer.Id] = markers;
                            ClientWorldSightingsReceived?.Invoke(peer.Id, markers);
                        }
                        break;

                    case PacketWorldSnapshot:
                        if (!_isHost)
                            WorldSnapshotReceived?.Invoke(ReadWorldObjects(reader));
                        break;

                    case PacketClientEntityInteraction:
                        if (_isHost)
                        {
                            ulong networkId = reader.GetULong();
                            ushort actionId = reader.GetUShort();
                            string payload = reader.GetString(ReplicatedEntityState.MaximumPayloadLength);
                            if (networkId != 0 && payload.Length <= ReplicatedEntityState.MaximumPayloadLength &&
                                _authoritativeEntities.ContainsKey(networkId))
                                EntityInteractionRequested?.Invoke(peer.Id,
                                    new EntityInteractionRequest(networkId, actionId, payload));
                        }
                        break;

                    case PacketHostEntityState:
                        if (!_isHost)
                            EntityStateReceived?.Invoke(ReadEntityState(reader));
                        break;

                    case PacketClientInventoryAction:
                        if (_isHost)
                        {
                            var action = (InventoryAction)reader.GetByte();
                            int slot = reader.GetInt();
                            int targetSlot = reader.GetInt();
                            string techType = reader.GetString(InventoryStack.MaximumTechTypeLength);
                            int amount = reader.GetInt();
                            if (Enum.IsDefined(typeof(InventoryAction), action) &&
                                slot >= 0 && slot < PlayerInventorySnapshot.MaximumSlots &&
                                targetSlot >= -1 && targetSlot < PlayerInventorySnapshot.MaximumSlots &&
                                !string.IsNullOrWhiteSpace(techType) && techType.Length <= InventoryStack.MaximumTechTypeLength &&
                                amount >= 1 && amount <= InventoryStack.MaximumAmount &&
                                IsInventoryActionConsistent(peer.Id, action, slot, targetSlot, techType, amount))
                                InventoryActionRequested?.Invoke(peer.Id,
                                    new InventoryActionRequest(action, slot, targetSlot, techType, amount));
                        }
                        break;

                    case PacketPrivateInventorySnapshot:
                        if (!_isHost)
                            PrivateInventorySnapshotReceived?.Invoke(ReadInventorySnapshot(reader));
                        break;

                    case PacketClientPickupRequest:
                        if (_isHost)
                        {
                            ulong requestId = reader.GetULong();
                            ulong networkId = reader.GetULong();
                            if (requestId == 0 || networkId == 0)
                                break;

                            if (!_authoritativeEntities.TryGetValue(networkId, out ReplicatedEntityState? item) ||
                                item.Kind != ReplicatedEntityKind.Item ||
                                _pendingPickupClaims.ContainsKey(networkId) ||
                                (_lastPickupRequestIds.TryGetValue(peer.Id, out ulong lastRequestId) &&
                                    requestId <= lastRequestId))
                            {
                                SendPickupResult(peer, requestId, networkId, false, -1, 0);
                                break;
                            }

                            _lastPickupRequestIds[peer.Id] = requestId;
                            _pendingPickupClaims[networkId] = new PickupClaim(peer.Id, requestId);
                            Action<int, WorldPickupRequest>? pickupHandler = WorldPickupRequested;
                            if (pickupHandler == null)
                            {
                                _pendingPickupClaims.Remove(networkId);
                                SendPickupResult(peer, requestId, networkId, false, -1, 0);
                            }
                            else
                            {
                                try { pickupHandler.Invoke(peer.Id, new WorldPickupRequest(requestId, networkId)); }
                                catch
                                {
                                    _pendingPickupClaims.Remove(networkId);
                                    SendPickupResult(peer, requestId, networkId, false, -1, 0);
                                    throw;
                                }
                            }
                        }
                        break;

                    case PacketHostPickupResult:
                        if (!_isHost)
                        {
                            ulong requestId = reader.GetULong();
                            ulong networkId = reader.GetULong();
                            bool accepted = reader.GetBool();
                            int techTypeId = reader.GetInt();
                            int amount = reader.GetInt();
                            if (requestId != 0 && networkId != 0 &&
                                (accepted ? techTypeId >= 0 && amount > 0 && amount <= 255
                                          : techTypeId == -1 && amount == 0))
                                WorldPickupResultReceived?.Invoke(
                                    new WorldPickupResult(requestId, networkId, accepted, techTypeId, amount));
                        }
                        break;

                    case PacketClientPickupCommit:
                        if (_isHost)
                        {
                            ulong requestId = reader.GetULong();
                            ulong networkId = reader.GetULong();
                            bool succeeded = reader.GetBool();
                            var request = new WorldPickupRequest(requestId, networkId);
                            bool committed = false;
                            if (requestId != 0 && networkId != 0 &&
                                _pendingPickupClaims.TryGetValue(networkId, out PickupClaim claim) &&
                                claim.PeerId == peer.Id && claim.RequestId == requestId)
                            {
                                if (succeeded &&
                                    _authoritativeEntities.TryGetValue(networkId, out ReplicatedEntityState? item) &&
                                    item.Kind == ReplicatedEntityKind.Item && item.Sequence < uint.MaxValue)
                                {
                                    _pendingPickupClaims.Remove(networkId);
                                    var despawn = new ReplicatedEntityState(item.NetworkId, item.Kind,
                                        ReplicatedEntityOperation.Despawn, item.Sequence + 1,
                                        item.X, item.Y, item.Z, item.Yaw, item.Pitch, item.Roll,
                                        0f, 0f, 0f, 0, 0, item.Payload);
                                    PublishEntityState(despawn);
                                    committed = true;
                                    WorldPickupCommitted?.Invoke(peer.Id, request, true);
                                }
                                else
                                {
                                    _pendingPickupClaims.Remove(networkId);
                                    ReleasePickupReservation(peer.Id);
                                    WorldPickupCommitted?.Invoke(peer.Id, request, false);
                                }
                            }
                            var response = new NetDataWriter();
                            response.Put(PacketHostPickupCommitted);
                            response.Put(requestId);
                            response.Put(networkId);
                            response.Put(committed);
                            peer.Send(response, DeliveryMethod.ReliableOrdered);
                        }
                        break;

                    case PacketHostPickupCommitted:
                        if (!_isHost)
                        {
                            ulong requestId = reader.GetULong();
                            ulong networkId = reader.GetULong();
                            bool committed = reader.GetBool();
                            if (requestId != 0 && networkId != 0)
                                WorldPickupCommitted?.Invoke(-1,
                                    new WorldPickupRequest(requestId, networkId), committed);
                        }
                        break;

                    case PacketClientWorldDrop:
                        if (_isHost)
                        {
                            ulong requestId = reader.GetULong();
                            string techType = reader.GetString(WorldDropRequest.MaximumTechTypeLength);
                            float x = reader.GetFloat();
                            float y = reader.GetFloat();
                            float z = reader.GetFloat();
                            float yaw = reader.GetFloat();
                            if (requestId == 0 ||
                                (_lastWorldDropRequestIds.TryGetValue(peer.Id, out ulong lastDropId) &&
                                    requestId <= lastDropId) ||
                                string.IsNullOrWhiteSpace(techType) ||
                                techType.Length > WorldDropRequest.MaximumTechTypeLength)
                                break;

                            _lastWorldDropRequestIds[peer.Id] = requestId;
                            WorldDropRequested?.Invoke(peer.Id,
                                new WorldDropRequest(requestId, techType, x, y, z, yaw));
                        }
                        break;

                    case PacketClientAnimation:
                        if (_isHost)
                        {
                            PlayerAnimationSnapshot snapshot = ReadAnimationSnapshot(reader);
                            if (!_peerAnimationSnapshots.TryGetValue(peer.Id, out PlayerAnimationSnapshot? previous) ||
                                snapshot.Sequence > previous.Sequence)
                            {
                                _peerAnimationSnapshots[peer.Id] = snapshot;
                                RemoteAnimationReceived?.Invoke(peer.Id, snapshot);
                                BroadcastRemoteAnimation(peer.Id, snapshot, peer);
                            }
                        }
                        break;

                    case PacketHostAnimation:
                        if (!_isHost)
                        {
                            int playerId = reader.GetInt();
                            PlayerAnimationSnapshot snapshot = ReadAnimationSnapshot(reader);
                            if (!_receivedAnimationSequences.TryGetValue(playerId, out uint previousSequence) ||
                                snapshot.Sequence > previousSequence)
                            {
                                _receivedAnimationSequences[playerId] = snapshot.Sequence;
                                RemoteAnimationReceived?.Invoke(playerId, snapshot);
                            }
                        }
                        break;

                    case PacketClientInventorySnapshot:
                        if (_isHost)
                        {
                            PlayerInventorySnapshot snapshot = ReadInventorySnapshot(reader);
                            if (!_clientReportedInventories.TryGetValue(peer.Id, out PlayerInventorySnapshot? previous) ||
                                snapshot.Sequence > previous.Sequence)
                            {
                                if (previous != null &&
                                    _pendingInventoryReservations.TryGetValue(peer.Id, out int reservations))
                                {
                                    int newlyOccupied = Math.Max(0,
                                        CountMainInventorySlots(snapshot) - CountMainInventorySlots(previous));
                                    int remaining = Math.Max(0, reservations - newlyOccupied);
                                    if (remaining == 0) _pendingInventoryReservations.Remove(peer.Id);
                                    else _pendingInventoryReservations[peer.Id] = remaining;
                                }
                                _clientReportedInventories[peer.Id] = snapshot;
                                RemotePrivateInventorySnapshotReceived?.Invoke(peer.Id, snapshot);
                            }
                        }
                        break;

                    case PacketClientAnimationTrigger:
                        if (_isHost)
                        {
                            PlayerAnimationTriggerEvent trigger =
                                new PlayerAnimationTriggerEvent(reader.GetByte(), reader.GetInt());
                            RemoteAnimationTriggerReceived?.Invoke(peer.Id, trigger);
                            BroadcastRemoteAnimationTrigger(peer.Id, trigger, peer);
                        }
                        break;

                    case PacketHostAnimationTrigger:
                        if (!_isHost)
                        {
                            int playerId = reader.GetInt();
                            PlayerAnimationTriggerEvent trigger =
                                new PlayerAnimationTriggerEvent(reader.GetByte(), reader.GetInt());
                            RemoteAnimationTriggerReceived?.Invoke(playerId, trigger);
                        }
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

    public void SendLocalPose(float x, float y, float z, float yaw) => SendLocalPose(x, y, z, yaw, 0f, 0f, 0f);

    public void SendLocalPose(float x, float y, float z, float yaw, float velocityX, float velocityY, float velocityZ)
    {
        if (_manager == null || _manager.ConnectedPeersCount == 0)
            return;

        var writer = new NetDataWriter();
        if (_isHost)
        {
            writer.Put(PacketHostPose);
            writer.Put(-1);
            writer.Put(x);
            writer.Put(y);
            writer.Put(z);
            writer.Put(yaw);
            writer.Put(velocityX); writer.Put(velocityY); writer.Put(velocityZ);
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
            writer.Put(velocityX); writer.Put(velocityY); writer.Put(velocityZ);
            foreach (NetPeer peer in _manager.ConnectedPeerList)
                peer.Send(writer, DeliveryMethod.Sequenced);
        }
    }

    /// <summary>Clients publish nearby beacon and creature sightings; host assigns their owner ID.</summary>
    public void SendClientWorldSightings(IReadOnlyList<WorldObjectSnapshot> markers)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientMapMarkers);
        WriteWorldObjects(writer, markers, null);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host publishes its creature sightings and the combined beacon list.</summary>
    public void BroadcastWorldSnapshot(IReadOnlyList<WorldObjectSnapshot> hostObjects)
    {
        if (!_isHost || _manager == null)
            return;

        var combined = new List<WorldObjectSnapshot>();
        AddBounded(combined, hostObjects);
        foreach (List<WorldObjectSnapshot> markers in _remoteWorldSightings.Values)
            AddBounded(combined, markers);
        WorldSnapshotReceived?.Invoke(combined);
        if (_manager.ConnectedPeersCount == 0)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketWorldSnapshot);
        WriteWorldObjects(writer, combined, null);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }


    /// <summary>
    /// Publishes a host-authoritative entity lifecycle/state update. Spawn and despawn
    /// are reliable; frequent transform/state snapshots are sequenced to avoid stale queues.
    /// </summary>
    public void PublishEntityState(ReplicatedEntityState state)
    {
        if (!_isHost || _manager == null || state == null)
            return;

        if (state.Operation == ReplicatedEntityOperation.Despawn)
        {
            if (!_authoritativeEntities.TryGetValue(state.NetworkId, out ReplicatedEntityState? existing) ||
                state.Sequence <= existing.Sequence)
                return;
            _authoritativeEntities.Remove(state.NetworkId);
        }
        else
        {
            if (_authoritativeEntities.Count >= MaximumReplicatedEntities &&
                !_authoritativeEntities.ContainsKey(state.NetworkId))
            {
                SetStatus("Replicated entity limit reached; refusing new entity.");
                return;
            }

            if (_authoritativeEntities.TryGetValue(state.NetworkId, out ReplicatedEntityState? previous) &&
                state.Sequence <= previous.Sequence)
                return;
            _authoritativeEntities[state.NetworkId] = state;
        }

        EntityStateReceived?.Invoke(state);
        var writer = new NetDataWriter();
        writer.Put(PacketHostEntityState);
        WriteEntityState(writer, state);
        DeliveryMethod delivery = state.Operation == ReplicatedEntityOperation.State
            ? DeliveryMethod.Sequenced
            : DeliveryMethod.ReliableOrdered;
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, delivery);
    }

    /// <summary>
    /// Clients request interactions; they never directly mutate authoritative entity state.
    /// The game adapter on the host must validate the request before changing the world.
    /// </summary>
    public void SendEntityInteractionRequest(EntityInteractionRequest request)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || request == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientEntityInteraction);
        writer.Put(request.NetworkId);
        writer.Put(request.ActionId);
        writer.Put(request.Payload);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Returns true only when the host has a recent owner inventory snapshot and
    /// the player's main inventory has an unoccupied cell, including pending grants.
    /// </summary>
    public bool CanPeerReceivePickup(int peerId)
    {
        if (!_isHost || !_clientReportedInventories.TryGetValue(peerId, out PlayerInventorySnapshot? snapshot))
            return false;
        int occupied = CountMainInventorySlots(snapshot);
        int reserved = _pendingInventoryReservations.TryGetValue(peerId, out int pending) ? pending : 0;
        return occupied + reserved < snapshot.Capacity;
    }

    private static int CountMainInventorySlots(PlayerInventorySnapshot snapshot)
    {
        int occupiedCells = 0;
        foreach (InventoryStack stack in snapshot.Stacks)
            if (stack.Slot < snapshot.Capacity)
                occupiedCells += stack.Area;
        return occupiedCells;
    }

    /// <summary>Consumes one owner-reported item after a host-side drop request passes game checks.</summary>
    public bool TryConsumePeerInventoryItem(int peerId, string techType)
    {
        if (!_isHost || string.IsNullOrWhiteSpace(techType) ||
            !_clientReportedInventories.TryGetValue(peerId, out PlayerInventorySnapshot? snapshot))
            return false;

        var remaining = new List<InventoryStack>(snapshot.Stacks.Count);
        bool consumed = false;
        foreach (InventoryStack stack in snapshot.Stacks)
        {
            if (!consumed && string.Equals(stack.TechType, techType, StringComparison.Ordinal))
            {
                consumed = true;
                if (stack.Amount > 1)
                    remaining.Add(new InventoryStack(stack.Slot, stack.TechType,
                        stack.Amount - 1, stack.Width, stack.Height));
                continue;
            }
            remaining.Add(stack);
        }

        if (!consumed) return false;
        _clientReportedInventories[peerId] =
            new PlayerInventorySnapshot(snapshot.Sequence, remaining, snapshot.Capacity);
        return true;
    }

    /// <summary>Send a completed native drop to the host for authoritative world registration.</summary>
    public void SendWorldDropRequest(WorldDropRequest request)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || request == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientWorldDrop);
        writer.Put(request.RequestId);
        writer.Put(request.TechType);
        writer.Put(request.X); writer.Put(request.Y); writer.Put(request.Z);
        writer.Put(request.Yaw);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// A client sends its own inventory snapshot to the host. The host stores it
    /// under the sending peer ID and never broadcasts it to other players.
    /// </summary>
    public void SendLocalPrivateInventorySnapshot(PlayerInventorySnapshot snapshot)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || snapshot == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientInventorySnapshot);
        WriteInventorySnapshot(writer, snapshot);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Publishes a player's inventory to that player only; never broadcasts it.</summary>
    public void PublishPrivateInventorySnapshot(int peerId, PlayerInventorySnapshot snapshot)
    {
        if (!_isHost || _manager == null || snapshot == null) return;
        NetPeer? target = null;
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            if (peer.Id == peerId) { target = peer; break; }
        if (target == null) return;
        if (_playerInventories.TryGetValue(peerId, out PlayerInventorySnapshot? previous) && snapshot.Sequence <= previous.Sequence) return;
        _playerInventories[peerId] = snapshot;
        SendPrivateInventorySnapshot(target, snapshot);
    }
    /// <summary>Send a one-shot local Animator trigger to the host for reliable relay.</summary>
    public void SendLocalAnimationTrigger(PlayerAnimationTriggerEvent trigger)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || trigger == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientAnimationTrigger);
        writer.Put(trigger.AnimatorIndex);
        writer.Put(trigger.NameHash);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Publish a one-shot trigger from the host to all clients.</summary>
    public void PublishLocalAnimationTrigger(PlayerAnimationTriggerEvent trigger)
    {
        if (!_isHost || _manager == null || trigger == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketHostAnimationTrigger);
        writer.Put(-1);
        writer.Put(trigger.AnimatorIndex);
        writer.Put(trigger.NameHash);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void BroadcastRemoteAnimationTrigger(int playerId,
        PlayerAnimationTriggerEvent trigger, NetPeer source)
    {
        if (_manager == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketHostAnimationTrigger);
        writer.Put(playerId);
        writer.Put(trigger.AnimatorIndex);
        writer.Put(trigger.NameHash);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            if (peer.Id != source.Id)
                peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Clients publish their local Animator parameters to the host. The host relays
    /// the snapshot to other players; it never asks clients to execute remote game code.
    /// </summary>
    public void SendLocalAnimationState(PlayerAnimationSnapshot snapshot)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || snapshot == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientAnimation);
        WriteAnimationSnapshot(writer, snapshot);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.Sequenced);
    }

    /// <summary>Host publishes its own animation state to all connected clients.</summary>
    public void PublishLocalAnimationState(PlayerAnimationSnapshot snapshot)
    {
        if (!_isHost || _manager == null || snapshot == null)
            return;
        if (_hostAnimationSnapshot != null && snapshot.Sequence <= _hostAnimationSnapshot.Sequence)
            return;
        _hostAnimationSnapshot = snapshot;
        var writer = new NetDataWriter();
        writer.Put(PacketHostAnimation);
        writer.Put(-1);
        WriteAnimationSnapshot(writer, snapshot);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.Sequenced);
    }

    private void BroadcastRemoteAnimation(int playerId, PlayerAnimationSnapshot snapshot, NetPeer source)
    {
        if (_manager == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketHostAnimation);
        writer.Put(playerId);
        WriteAnimationSnapshot(writer, snapshot);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            if (peer.Id != source.Id)
                peer.Send(writer, DeliveryMethod.Sequenced);
    }

    private void SendAnimationSnapshotsToPeer(NetPeer peer)
    {
        if (_hostAnimationSnapshot != null)
        {
            var hostWriter = new NetDataWriter();
            hostWriter.Put(PacketHostAnimation);
            hostWriter.Put(-1);
            WriteAnimationSnapshot(hostWriter, _hostAnimationSnapshot);
            peer.Send(hostWriter, DeliveryMethod.Sequenced);
        }

        foreach (KeyValuePair<int, PlayerAnimationSnapshot> pair in _peerAnimationSnapshots)
        {
            var writer = new NetDataWriter();
            writer.Put(PacketHostAnimation);
            writer.Put(pair.Key);
            WriteAnimationSnapshot(writer, pair.Value);
            peer.Send(writer, DeliveryMethod.Sequenced);
        }
    }

    private static void WriteAnimationSnapshot(NetDataWriter writer, PlayerAnimationSnapshot snapshot)
    {
        writer.Put(snapshot.Sequence);
        writer.Put(snapshot.Parameters.Count);
        foreach (PlayerAnimationParameter parameter in snapshot.Parameters)
        {
            writer.Put(parameter.AnimatorIndex);
            writer.Put(parameter.NameHash);
            writer.Put((byte)parameter.Kind);
            switch (parameter.Kind)
            {
                case PlayerAnimationParameterKind.Float: writer.Put(parameter.FloatValue); break;
                case PlayerAnimationParameterKind.Integer: writer.Put(parameter.IntegerValue); break;
                case PlayerAnimationParameterKind.Boolean: writer.Put(parameter.BooleanValue); break;
                default: throw new InvalidOperationException("Unsupported animation parameter kind.");
            }
        }
    }

    private static PlayerAnimationSnapshot ReadAnimationSnapshot(NetDataReader reader)
    {
        uint sequence = reader.GetUInt();
        int count = reader.GetInt();
        if (count < 0 || count > PlayerAnimationSnapshot.MaximumParameters)
            throw new InvalidOperationException("Animation parameter count is invalid.");

        var parameters = new List<PlayerAnimationParameter>(count);
        for (int i = 0; i < count; i++)
        {
            byte animatorIndex = reader.GetByte();
            int nameHash = reader.GetInt();
            var kind = (PlayerAnimationParameterKind)reader.GetByte();
            float floatValue = 0f;
            int integerValue = 0;
            bool booleanValue = false;
            switch (kind)
            {
                case PlayerAnimationParameterKind.Float: floatValue = reader.GetFloat(); break;
                case PlayerAnimationParameterKind.Integer: integerValue = reader.GetInt(); break;
                case PlayerAnimationParameterKind.Boolean: booleanValue = reader.GetBool(); break;
                default: throw new InvalidOperationException("Animation parameter type is invalid.");
            }
            parameters.Add(new PlayerAnimationParameter(animatorIndex, nameHash,
                kind, floatValue, integerValue, booleanValue));
        }
        return new PlayerAnimationSnapshot(sequence, parameters);
    }

    /// <summary>Client asks the host to claim a world pickup by stable network ID only.</summary>
    public void SendWorldPickupRequest(WorldPickupRequest request)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || request == null)
            return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientPickupRequest);
        writer.Put(request.RequestId);
        writer.Put(request.NetworkId);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>
    /// Host completes a pickup only after its game adapter has validated range,
    /// ownership and the actual Pickupable object. Accepted grants are sent only
    /// to the requesting peer; item type/count are never client supplied.
    /// </summary>
    /// <summary>
    /// First phase: validate the host-side pickup and reserve capacity, but do not
    /// despawn the world item. The client must execute the native pickup and ACK.
    /// </summary>
    public bool CompleteWorldPickupRequest(int peerId, WorldPickupRequest request,
        bool accepted, int techTypeId = -1, int amount = 0)
    {
        if (!_isHost || _manager == null || request == null ||
            !_pendingPickupClaims.TryGetValue(request.NetworkId, out PickupClaim claim) ||
            claim.PeerId != peerId || claim.RequestId != request.RequestId ||
            !_authoritativeEntities.TryGetValue(request.NetworkId, out ReplicatedEntityState? item) ||
            item.Kind != ReplicatedEntityKind.Item)
            return false;

        if (accepted && (!CanPeerReceivePickup(peerId) || techTypeId < 0 ||
            amount <= 0 || amount > 255 || item.Sequence == uint.MaxValue))
            accepted = false;

        NetPeer? recipient = null;
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            if (peer.Id == peerId) { recipient = peer; break; }
        if (recipient == null)
        {
            _pendingPickupClaims.Remove(request.NetworkId);
            return false;
        }

        if (accepted)
        {
            _pendingInventoryReservations[peerId] =
                (_pendingInventoryReservations.TryGetValue(peerId, out int existingReservations)
                    ? existingReservations : 0) + amount;
        }
        else
        {
            _pendingPickupClaims.Remove(request.NetworkId);
        }

        SendPickupResult(recipient, request.RequestId, request.NetworkId,
            accepted, accepted ? techTypeId : -1, accepted ? amount : 0);
        return true;
    }

    /// <summary>Client acknowledges whether the native game accepted the item.</summary>
    public void SendWorldPickupCommit(WorldPickupRequest request, bool succeeded)
    {
        if (_isHost || _manager == null || request == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientPickupCommit);
        writer.Put(request.RequestId);
        writer.Put(request.NetworkId);
        writer.Put(succeeded);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private void ReleasePickupReservation(int peerId)
    {
        if (!_pendingInventoryReservations.TryGetValue(peerId, out int reserved)) return;
        if (reserved <= 1) _pendingInventoryReservations.Remove(peerId);
        else _pendingInventoryReservations[peerId] = reserved - 1;
    }

    private static void SendPickupResult(NetPeer recipient, ulong requestId,
        ulong networkId, bool accepted, int techTypeId, int amount)
    {
        var writer = new NetDataWriter();
        writer.Put(PacketHostPickupResult);
        writer.Put(requestId);
        writer.Put(networkId);
        writer.Put(accepted);
        writer.Put(accepted ? techTypeId : -1);
        writer.Put(accepted ? amount : 0);
        recipient.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private bool IsInventoryActionConsistent(int peerId, InventoryAction action,
        int slot, int targetSlot, string techType, int amount)
    {
        // A remote peer's action is only an intent. Require a recent owner-reported
        // source slot and matching TechType/amount before exposing it to a game adapter.
        if (!_clientReportedInventories.TryGetValue(peerId, out PlayerInventorySnapshot? snapshot))
            return false;

        InventoryStack? source = null;
        foreach (InventoryStack stack in snapshot.Stacks)
            if (stack.Slot == slot) { source = stack; break; }

        if (source == null || !string.Equals(source.TechType, techType, StringComparison.Ordinal) ||
            amount > source.Amount)
            return false;

        switch (action)
        {
            case InventoryAction.Drop:
                return targetSlot == -1;
            case InventoryAction.Move:
                return targetSlot >= 0 && targetSlot != slot;
            case InventoryAction.Use:
            case InventoryAction.Pickup:
                return targetSlot == -1;
            default:
                return false;
        }
    }

    /// <summary>Client sends an intent; the host-side game adapter must validate it.</summary>
    public void SendInventoryActionRequest(InventoryActionRequest request)
    {
        if (_isHost || _manager == null || _manager.ConnectedPeersCount == 0 || request == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketClientInventoryAction);
        writer.Put((byte)request.Action);
        writer.Put(request.Slot);
        writer.Put(request.TargetSlot);
        writer.Put(request.TechType);
        writer.Put(request.Amount);
        foreach (NetPeer peer in _manager.ConnectedPeerList) peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }
    private void SendPrivateInventorySnapshotToPeer(NetPeer peer)
    {
        if (_playerInventories.TryGetValue(peer.Id, out PlayerInventorySnapshot? snapshot))
            SendPrivateInventorySnapshot(peer, snapshot);
    }
    private static void SendPrivateInventorySnapshot(NetPeer peer, PlayerInventorySnapshot snapshot)
    {
        var writer = new NetDataWriter();
        writer.Put(PacketPrivateInventorySnapshot);
        WriteInventorySnapshot(writer, snapshot);
        peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private static void WriteInventorySnapshot(NetDataWriter writer, PlayerInventorySnapshot snapshot)
    {
        writer.Put(snapshot.Sequence);
        writer.Put(snapshot.Capacity);
        writer.Put(snapshot.Stacks.Count);
        foreach (InventoryStack stack in snapshot.Stacks)
        {
            writer.Put(stack.Slot);
            writer.Put(stack.TechType);
            writer.Put(stack.Amount);
            writer.Put(stack.Width);
            writer.Put(stack.Height);
        }
    }

    private static PlayerInventorySnapshot ReadInventorySnapshot(NetDataReader reader)
    {
        uint sequence = reader.GetUInt();
        int capacity = reader.GetInt();
        int count = reader.GetInt();
        if (capacity < 1 || capacity > PlayerInventorySnapshot.MaximumSlots)
            throw new InvalidOperationException("Inventory capacity is invalid.");
        if (count < 0 || count > PlayerInventorySnapshot.MaximumStacks) throw new InvalidOperationException("Inventory stack count is invalid.");
        var stacks = new List<InventoryStack>(count);
        for (int i = 0; i < count; i++)
        {
            int slot = reader.GetInt();
            string techType = reader.GetString(InventoryStack.MaximumTechTypeLength);
            int amount = reader.GetInt();
            int width = reader.GetInt();
            int height = reader.GetInt();
            stacks.Add(new InventoryStack(slot, techType, amount, width, height));
        }
        return new PlayerInventorySnapshot(sequence, stacks, capacity);
    }

    private void SendEntitySnapshotToPeer(NetPeer peer)
    {
        const int entitiesPerPacket = 64;
        if (_authoritativeEntities.Count == 0) return;
        var batch = new List<ReplicatedEntityState>(entitiesPerPacket);
        foreach (ReplicatedEntityState state in _authoritativeEntities.Values)
        {
            batch.Add(state);
            if (batch.Count == entitiesPerPacket)
            {
                SendEntityBatch(peer, batch);
                batch.Clear();
            }
        }
        if (batch.Count > 0) SendEntityBatch(peer, batch);
    }

    private static void SendEntityBatch(NetPeer peer, IReadOnlyList<ReplicatedEntityState> states)
    {
        foreach (ReplicatedEntityState state in states)
        {
            var writer = new NetDataWriter();
            writer.Put(PacketHostEntityState);
            WriteEntityState(writer, state);
            peer.Send(writer, state.Operation == ReplicatedEntityOperation.State
                ? DeliveryMethod.Sequenced : DeliveryMethod.ReliableOrdered);
        }
    }

    private static void WriteEntityState(NetDataWriter writer, ReplicatedEntityState state)
    {
        writer.Put(state.NetworkId);
        writer.Put((byte)state.Kind);
        writer.Put((byte)state.Operation);
        writer.Put(state.Sequence);
        writer.Put(state.X); writer.Put(state.Y); writer.Put(state.Z);
        writer.Put(state.Yaw); writer.Put(state.Pitch); writer.Put(state.Roll);
        writer.Put(state.VelocityX); writer.Put(state.VelocityY); writer.Put(state.VelocityZ);
        writer.Put(state.AnimationState);
        writer.Put(state.StateFlags);
        writer.Put(state.Payload);
    }

    private static ReplicatedEntityState ReadEntityState(NetDataReader reader)
    {
        ulong networkId = reader.GetULong();
        var kind = (ReplicatedEntityKind)reader.GetByte();
        var operation = (ReplicatedEntityOperation)reader.GetByte();
        uint sequence = reader.GetUInt();
        float x = reader.GetFloat(); float y = reader.GetFloat(); float z = reader.GetFloat();
        float yaw = reader.GetFloat(); float pitch = reader.GetFloat(); float roll = reader.GetFloat();
        float vx = reader.GetFloat(); float vy = reader.GetFloat(); float vz = reader.GetFloat();
        ushort animation = reader.GetUShort();
        uint flags = reader.GetUInt();
        string payload = reader.GetString(ReplicatedEntityState.MaximumPayloadLength);
        return new ReplicatedEntityState(networkId, kind, operation, sequence,
            x, y, z, yaw, pitch, roll, vx, vy, vz, animation, flags, payload);
    }

    private static void AddBounded(List<WorldObjectSnapshot> target, IReadOnlyList<WorldObjectSnapshot> source)
    {
        for (int i = 0; i < source.Count && target.Count < MaximumWorldObjects; i++)
            target.Add(source[i]);
    }

    private static void WriteWorldObjects(NetDataWriter writer, IReadOnlyList<WorldObjectSnapshot> objects,
        WorldObjectKind? onlyKind)
    {
        int count = 0;
        for (int i = 0; i < objects.Count && count < MaximumWorldObjects; i++)
            if (!onlyKind.HasValue || objects[i].Kind == onlyKind.Value) count++;
        writer.Put(count);
        int written = 0;
        for (int i = 0; i < objects.Count && written < MaximumWorldObjects; i++)
        {
            WorldObjectSnapshot item = objects[i];
            if (onlyKind.HasValue && item.Kind != onlyKind.Value) continue;
            writer.Put(item.OwnerId);
            writer.Put(item.ObjectId);
            writer.Put((byte)item.Kind);
            string label = item.Label ?? string.Empty;
            if (label.Length > 64) label = label.Substring(0, 64);
            writer.Put(label);
            writer.Put(item.X);
            writer.Put(item.Y);
            writer.Put(item.Z);
            writer.Put(item.Yaw);
            written++;
        }
    }

    private static List<WorldObjectSnapshot> ReadWorldObjects(NetDataReader reader)
    {
        int count = reader.GetInt();
        if (count < 0 || count > MaximumWorldObjects)
            throw new InvalidOperationException("World snapshot object count is invalid.");

        var result = new List<WorldObjectSnapshot>(count);
        for (int i = 0; i < count; i++)
        {
            int ownerId = reader.GetInt();
            int objectId = reader.GetInt();
            byte rawKind = reader.GetByte();
            string label = reader.GetString(64);
            float x = reader.GetFloat();
            float y = reader.GetFloat();
            float z = reader.GetFloat();
            float yaw = reader.GetFloat();
            if (rawKind != (byte)WorldObjectKind.Beacon &&
                rawKind != (byte)WorldObjectKind.Creature &&
                rawKind != (byte)WorldObjectKind.Item)
                continue;
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y) ||
                float.IsNaN(z) || float.IsInfinity(z) || float.IsNaN(yaw) || float.IsInfinity(yaw))
                continue;
            result.Add(new WorldObjectSnapshot(ownerId, objectId, (WorldObjectKind)rawKind, label, x, y, z, yaw));
        }
        return result;
    }

    private void BroadcastRemotePose(int playerId, float x, float y, float z, float yaw, float velocityX, float velocityY, float velocityZ, NetPeer source)
    {
        if (_manager == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketHostPose);
        writer.Put(playerId);
        writer.Put(x);
        writer.Put(y);
        writer.Put(z);
        writer.Put(yaw);
        writer.Put(velocityX); writer.Put(velocityY); writer.Put(velocityZ);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            if (peer.Id != source.Id) peer.Send(writer, DeliveryMethod.Sequenced);
    }

    private void BroadcastPlayerLeft(int playerId)
    {
        if (_manager == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketPlayerLeft);
        writer.Put(playerId);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private static bool IsValidPose(float x, float y, float z, float yaw,
        float velocityX, float velocityY, float velocityZ)
    {
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(yaw) ||
            !Finite(velocityX) || !Finite(velocityY) || !Finite(velocityZ))
            return false;
        if (Math.Abs(x) > 100000f || Math.Abs(y) > 100000f || Math.Abs(z) > 100000f ||
            Math.Abs(yaw) > 360000f)
            return false;
        double speedSquared = (double)velocityX * velocityX +
            (double)velocityY * velocityY + (double)velocityZ * velocityZ;
        return speedSquared <= 2500.0;
    }

    private static bool IsHexCode(string value)
    {
        foreach (char character in value)
            if (!Uri.IsHexDigit(character)) return false;
        return true;
    }

    public void PollEvents() => _manager?.PollEvents();

    public void Stop()
    {
        _manager?.Stop();
        _manager = null;
        _isHost = false;
        _remoteWorldSightings.Clear();
        _authoritativeEntities.Clear();
        _playerInventories.Clear();
        _clientReportedInventories.Clear();
        _pendingInventoryReservations.Clear();
        _peerAnimationSnapshots.Clear();
        _receivedAnimationSequences.Clear();
        _hostAnimationSnapshot = null;
        _pendingPickupClaims.Clear();
        _lastPickupRequestIds.Clear();
        RoomCode = string.Empty;
        SetStatus("Not connected");
    }

    private void BroadcastPlayerCount()
    {
        if (_manager == null) return;
        var writer = new NetDataWriter();
        writer.Put(PacketPlayerCount);
        writer.Put(CurrentPlayerCount);
        foreach (NetPeer peer in _manager.ConnectedPeerList)
            peer.Send(writer, DeliveryMethod.ReliableOrdered);
    }

    private readonly struct PickupClaim
    {
        public int PeerId { get; }
        public ulong RequestId { get; }
        public PickupClaim(int peerId, ulong requestId) { PeerId = peerId; RequestId = requestId; }
    }

    private void SetStatus(string message) => StatusChanged?.Invoke(message);
    public void Dispose() => Stop();
}
