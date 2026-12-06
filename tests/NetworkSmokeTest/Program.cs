using System.Diagnostics;
using System.Collections.Generic;
using SubnauticaTogether.Network;

var inventory = new PlayerInventorySnapshot(7, new[]
{
    new InventoryStack(0, "Titanium", 3),
    new InventoryStack(4, "Copper", 1)
});
var animationSnapshot = new PlayerAnimationSnapshot(3, new[]
{
    new PlayerAnimationParameter(0, 101, PlayerAnimationParameterKind.Float, 0.75f, 0, false),
    new PlayerAnimationParameter(0, 102, PlayerAnimationParameterKind.Integer, 0f, 2, false),
    new PlayerAnimationParameter(1, 201, PlayerAnimationParameterKind.Boolean, 0f, 0, true)
});
if (animationSnapshot.Parameters.Count != 3 ||
    animationSnapshot.Parameters[0].FloatValue != 0.75f ||
    animationSnapshot.Parameters[1].IntegerValue != 2 ||
    !animationSnapshot.Parameters[2].BooleanValue)
{
    Console.Error.WriteLine("Player animation snapshot did not preserve typed Animator parameters.");
    return 20;
}
bool duplicateAnimationParameterRejected = false;
try
{
    _ = new PlayerAnimationSnapshot(4, new[]
    {
        new PlayerAnimationParameter(0, 7, PlayerAnimationParameterKind.Float, 0.5f, 0, false),
        new PlayerAnimationParameter(0, 7, PlayerAnimationParameterKind.Float, 0.8f, 0, false)
    });
}
catch (ArgumentException) { duplicateAnimationParameterRejected = true; }
if (!duplicateAnimationParameterRejected)
{
    Console.Error.WriteLine("Player animation snapshot accepted duplicate Animator parameter hashes.");
    return 21;
}
var animationTrigger = new PlayerAnimationTriggerEvent(1, 909);
if (animationTrigger.AnimatorIndex != 1 || animationTrigger.NameHash != 909)
{
    Console.Error.WriteLine("One-shot Animator trigger event did not preserve its Animator index and hash.");
    return 28;
}
bool invalidAnimationTriggerRejected = false;
try { _ = new PlayerAnimationTriggerEvent(PlayerAnimationSnapshot.MaximumAnimators, 909); }
catch (ArgumentOutOfRangeException) { invalidAnimationTriggerRejected = true; }
if (!invalidAnimationTriggerRejected)
{
    Console.Error.WriteLine("Animator trigger event accepted an invalid Animator index.");
    return 29;
}
if (inventory.Sequence != 7 || inventory.Capacity != PlayerInventorySnapshot.MaximumSlots ||
    inventory.Stacks.Count != 2 || inventory.Stacks[0].TechType != "Titanium" || inventory.Stacks[1].Slot != 4)
{
    Console.Error.WriteLine("Private inventory snapshot did not preserve player-local slots and stacks.");
    return 15;
}
var constrainedInventory = new PlayerInventorySnapshot(9, new[]
{
    new InventoryStack(0, "LargeLocker", 1, 2, 2)
}, 4);
if (constrainedInventory.Capacity != 4 || constrainedInventory.Stacks.Count != 1 ||
    constrainedInventory.Stacks[0].Area != 4)
{
    Console.Error.WriteLine("Inventory capacity was not preserved.");
    return 24;
}
bool invalidCapacityRejected = false;
try { _ = new PlayerInventorySnapshot(10, new[] { new InventoryStack(0, "Titanium", 1) }, 0); }
catch (ArgumentOutOfRangeException) { invalidCapacityRejected = true; }
if (!invalidCapacityRejected)
{
    Console.Error.WriteLine("Inventory snapshot accepted zero capacity.");
    return 25;
}
bool duplicateSlotRejected = false;
try { _ = new PlayerInventorySnapshot(8, new[] { new InventoryStack(2, "Titanium", 1), new InventoryStack(2, "Copper", 1) }); }
catch (ArgumentException) { duplicateSlotRejected = true; }
if (!duplicateSlotRejected) { Console.Error.WriteLine("Private inventory accepted duplicate slot indices."); return 16; }
bool invalidAmountRejected = false;
try { _ = new InventoryStack(0, "Titanium", 0); }
catch (ArgumentOutOfRangeException) { invalidAmountRejected = true; }
if (!invalidAmountRejected) { Console.Error.WriteLine("Private inventory accepted an invalid stack amount."); return 17; }

var worldTracker = new WorldEntityTracker();
var worldSpawn = worldTracker.Observe(-42, ReplicatedEntityKind.Creature, "Reefback",
    10f, 20f, 30f, 45f);
var worldUpdate = worldTracker.Observe(-42, ReplicatedEntityKind.Creature, "Reefback",
    11f, 20f, 30f, 50f);
if (worldSpawn.Operation != ReplicatedEntityOperation.Spawn ||
    worldUpdate.Operation != ReplicatedEntityOperation.State ||
    worldSpawn.NetworkId != worldUpdate.NetworkId ||
    worldUpdate.Sequence <= worldSpawn.Sequence)
{
    Console.Error.WriteLine("World tracker did not preserve stable identity and monotonic sequence.");
    return 13;
}
var itemSpawn = worldTracker.Observe(-43, ReplicatedEntityKind.Item, "Titanium",
    12f, 20f, 30f, 0f);
var itemUpdate = worldTracker.Observe(-43, ReplicatedEntityKind.Item, "Titanium",
    13f, 20f, 30f, 0f);
if (itemSpawn.Operation != ReplicatedEntityOperation.Spawn ||
    itemUpdate.Operation != ReplicatedEntityOperation.State ||
    itemSpawn.NetworkId != itemUpdate.NetworkId ||
    itemUpdate.Sequence <= itemSpawn.Sequence)
{
    Console.Error.WriteLine("World tracker did not preserve stable identity for a pickupable item.");
    return 23;
}
var worldDespawns = worldTracker.CompleteScan(new HashSet<int>());
if (worldDespawns.Count != 2 ||
    !worldDespawns.Exists(state => state.NetworkId == worldSpawn.NetworkId &&
        state.Operation == ReplicatedEntityOperation.Despawn &&
        state.Sequence > worldUpdate.Sequence) ||
    !worldDespawns.Exists(state => state.NetworkId == itemSpawn.NetworkId &&
        state.Kind == ReplicatedEntityKind.Item &&
        state.Operation == ReplicatedEntityOperation.Despawn &&
        state.Sequence > itemUpdate.Sequence) ||
    worldTracker.Count != 0)
{
    Console.Error.WriteLine("World tracker did not produce valid creature and item despawns after a complete scan.");
    return 14;
}

using var host = new LobbyNetwork();
using var client = new LobbyNetwork();
using var secondClient = new LobbyNetwork();

bool clientConnected = false;
bool hostReceivedClientPose = false;
bool hostReceivedClientMotion = false;
bool clientReceivedHostMotion = false;
bool clientReceivedHostPose = false;
bool clientReceivedWorldSnapshot = false;
bool hostReceivedCreatureSighting = false;
bool clientReceivedReplicatedEntity = false;
bool hostReceivedInteractionRequest = false;
bool hostReceivedPickupRequest = false;
bool clientReceivedPickupGrant = false;
bool clientReceivedPickupDespawn = false;
bool pickupCommitConfirmed = false;
bool pickupEntitySpawned = false;
bool pickupRequestSent = false;
bool hostObservedPeerDeparture = false;
bool secondClientConnected = false;
bool secondClientObservedHostLoss = false;
bool clientReceivedPrivateInventory = false;
bool secondClientReceivedPrivateInventory = false;
bool hostStoredClientPrivateInventory = false;
bool hostStoredFullClientInventory = false;
int clientPeerId = -1;
bool hostReceivedClientAnimation = false;
bool clientReceivedHostAnimation = false;
bool secondClientReceivedClientAnimation = false;
bool hostReceivedClientAnimationTrigger = false;
bool clientReceivedHostAnimationTrigger = false;
bool secondClientReceivedClientAnimationTrigger = false;
bool secondClientReceivedPickupGrant = false;
bool secondClientReceivedPickupDespawn = false;
bool secondClientReceivedPickupRejected = false;
bool secondClientPickupEntitySpawned = false;
bool secondPickupRequestSent = false;
bool inventoryActionSent = false;
bool invalidInventoryActionSent = false;
int acceptedInventoryActionCount = 0;
bool worldDropRequestSent = false;
bool duplicateWorldDropRequestSent = false;
int acceptedWorldDropCount = 0;

host.RemotePlayerLeft += id => { if (id >= 0) hostObservedPeerDeparture = true; };
host.RemotePrivateInventorySnapshotReceived += (peerId, snapshot) =>
{
    if (peerId < 0) return;
    clientPeerId = peerId;
    if (snapshot.Sequence == 12 && snapshot.Capacity == PlayerInventorySnapshot.MaximumSlots &&
        snapshot.Stacks.Count == 2 && snapshot.Stacks[0].TechType == "Titanium" &&
        snapshot.Stacks[1].TechType == "Copper")
        hostStoredClientPrivateInventory = true;
    if (snapshot.Sequence == 13 && snapshot.Capacity == 4 && snapshot.Stacks.Count == 1 &&
        snapshot.Stacks[0].Width == 2 && snapshot.Stacks[0].Height == 2)
        hostStoredFullClientInventory = true;
};
host.RemoteAnimationReceived += (id, snapshot) =>
{
    if (id >= 0 && snapshot.Sequence == animationSnapshot.Sequence &&
        snapshot.Parameters.Count == 3 && snapshot.Parameters[2].BooleanValue)
        hostReceivedClientAnimation = true;
};
host.RemoteAnimationTriggerReceived += (id, trigger) =>
{
    if (id >= 0 && trigger.AnimatorIndex == animationTrigger.AnimatorIndex &&
        trigger.NameHash == animationTrigger.NameHash)
        hostReceivedClientAnimationTrigger = true;
};
client.RemoteAnimationTriggerReceived += (id, trigger) =>
{
    if (id == -1 && trigger.AnimatorIndex == 2 && trigger.NameHash == 808)
        clientReceivedHostAnimationTrigger = true;
};
secondClient.RemoteAnimationTriggerReceived += (id, trigger) =>
{
    if (id >= 0 && trigger.AnimatorIndex == animationTrigger.AnimatorIndex &&
        trigger.NameHash == animationTrigger.NameHash)
        secondClientReceivedClientAnimationTrigger = true;
};
client.RemoteAnimationReceived += (id, snapshot) =>
{
    if (id == -1 && snapshot.Sequence == 9 &&
        snapshot.Parameters.Count == 3 && snapshot.Parameters[0].FloatValue == 0.25f)
        clientReceivedHostAnimation = true;
};
secondClient.RemoteAnimationReceived += (id, snapshot) =>
{
    if (id >= 0 && snapshot.Sequence == animationSnapshot.Sequence &&
        snapshot.Parameters.Count == 3 && snapshot.Parameters[1].IntegerValue == 2)
        secondClientReceivedClientAnimation = true;
};

host.RemotePlayerMotionReceived += (id, x, y, z, yaw, vx, vy, vz) =>
{
    if (id >= 0 && Math.Abs(vx - 1.5f) < 0.01f && Math.Abs(vy - 2.5f) < 0.01f && Math.Abs(vz - 3.5f) < 0.01f)
        hostReceivedClientMotion = true;
};

client.RemotePlayerMotionReceived += (id, x, y, z, yaw, vx, vy, vz) =>
{
    if (id == -1 && Math.Abs(vx - 4f) < 0.01f && Math.Abs(vy - 5f) < 0.01f && Math.Abs(vz - 6f) < 0.01f)
        clientReceivedHostMotion = true;
};

host.RemotePoseReceived += (id, x, y, z, yaw) =>
{
    if (id >= 0 && Math.Abs(x - 1.25f) < 0.01f &&
        Math.Abs(y - 2.5f) < 0.01f && Math.Abs(z - 3.75f) < 0.01f &&
        Math.Abs(yaw - 45f) < 0.01f)
        hostReceivedClientPose = true;
};

client.StatusChanged += message =>
{
    if (message.StartsWith("Connected to host.", StringComparison.Ordinal))
        clientConnected = true;
};

client.RemotePoseReceived += (id, x, y, z, yaw) =>
{
    if (id == -1 && Math.Abs(x - 10f) < 0.01f &&
        Math.Abs(y - 20f) < 0.01f && Math.Abs(z - 30f) < 0.01f &&
        Math.Abs(yaw - 90f) < 0.01f)
        clientReceivedHostPose = true;
};

secondClient.StatusChanged += message =>
{
    if (message.StartsWith("Connected to host.", StringComparison.Ordinal))
        secondClientConnected = true;
};
secondClient.ConnectionLost += () => secondClientObservedHostLoss = true;
secondClient.PrivateInventorySnapshotReceived += _ => secondClientReceivedPrivateInventory = true;
secondClient.WorldPickupResultReceived += result =>
{
    if (result.Accepted) secondClientReceivedPickupGrant = true;
    if (result.RequestId == 2 && !result.Accepted)
        secondClientReceivedPickupRejected = true;
};
secondClient.EntityStateReceived += state =>
{
    if (state.NetworkId != 0x1122334455667788UL ||
        state.Kind != ReplicatedEntityKind.Item) return;
    if (state.Operation == ReplicatedEntityOperation.Spawn)
        secondClientPickupEntitySpawned = true;
    if (state.Operation == ReplicatedEntityOperation.Despawn)
        secondClientReceivedPickupDespawn = true;
};

client.PrivateInventorySnapshotReceived += snapshot =>
{
    if (snapshot.Sequence == inventory.Sequence && snapshot.Stacks.Count == 2 &&
        snapshot.Stacks[0].TechType == "Titanium" && snapshot.Stacks[1].TechType == "Copper")
        clientReceivedPrivateInventory = true;
};

client.EntityStateReceived += state =>
{
    if (state.NetworkId == 0xAABBCCDDUL &&
        state.Kind == ReplicatedEntityKind.Creature &&
        state.Operation == ReplicatedEntityOperation.Spawn &&
        state.AnimationState == 3 &&
        state.Payload == "swimming")
        clientReceivedReplicatedEntity = true;
    if (state.NetworkId == 0x1122334455667788UL &&
        state.Kind == ReplicatedEntityKind.Item &&
        state.Operation == ReplicatedEntityOperation.Spawn)
        pickupEntitySpawned = true;
    if (state.NetworkId == 0x1122334455667788UL &&
        state.Kind == ReplicatedEntityKind.Item &&
        state.Operation == ReplicatedEntityOperation.Despawn)
        clientReceivedPickupDespawn = true;
};

client.WorldPickupResultReceived += result =>
{
    if (result.RequestId == 1 && result.NetworkId == 0x1122334455667788UL &&
        result.Accepted && result.TechTypeId == 123 && result.Amount == 1)
    {
        clientReceivedPickupGrant = true;
        // Simulate the native game accepting the item, then acknowledge phase two.
        client.SendWorldPickupCommit(
            new WorldPickupRequest(result.RequestId, result.NetworkId), true);
    }
};
host.WorldPickupCommitted += (peerId, request, committed) =>
{
    if (peerId >= 0 && request.RequestId == 1 &&
        request.NetworkId == 0x1122334455667788UL && committed)
        pickupCommitConfirmed = true;
};

host.WorldPickupRequested += (peerId, request) =>
{
    if (peerId < 0 || request.NetworkId != 0x1122334455667788UL) return;
    if (request.RequestId == 1)
    {
        hostReceivedPickupRequest = host.CompleteWorldPickupRequest(
            peerId, request, true, 123, 1);
    }
    else if (request.RequestId == 2)
    {
        host.CompleteWorldPickupRequest(peerId, request, false);
    }
};

host.EntityInteractionRequested += (peerId, request) =>
{
    if (peerId >= 0 && request.NetworkId == 0xAABBCCDDUL &&
        request.ActionId == 12 && request.Payload == "scan")
        hostReceivedInteractionRequest = true;
};

host.InventoryActionRequested += (peerId, request) =>
{
    if (peerId >= 0 && request.Action == InventoryAction.Move &&
        request.Slot == 1 && request.TargetSlot == 4 &&
        request.TechType == "Titanium" && request.Amount == 3)
    {
        acceptedInventoryActionCount++;
        host.PublishPrivateInventorySnapshot(peerId, inventory);
    }
};

host.WorldDropRequested += (peerId, request) =>
{
    if (peerId >= 0 && request.RequestId == 1 &&
        request.TechType == "Titanium" &&
        Math.Abs(request.X - 2f) < 0.01f &&
        Math.Abs(request.Y - 3f) < 0.01f &&
        Math.Abs(request.Z - 4f) < 0.01f &&
        host.TryConsumePeerInventoryItem(peerId, request.TechType))
        acceptedWorldDropCount++;
};

host.ClientWorldSightingsReceived += (ownerId, sightings) =>
{
    if (ownerId < 0) return;
    foreach (WorldObjectSnapshot item in sightings)
        if (item.Kind == WorldObjectKind.Creature && item.Label == "Reefback")
            hostReceivedCreatureSighting = true;
};

client.WorldSnapshotReceived += snapshot =>
{
    bool hostBeacon = false;
    bool clientCreature = false;
    bool hostPickupMarker = false;
    foreach (WorldObjectSnapshot item in snapshot)
    {
        if (item.Kind == WorldObjectKind.Beacon && item.Label == "Test Beacon" &&
            item.ObjectId == 42 && Math.Abs(item.X - 12.5f) < 0.01f)
            hostBeacon = true;
        if (item.Kind == WorldObjectKind.Creature && item.Label == "Reefback")
            clientCreature = true;
        if (item.Kind == WorldObjectKind.Item && item.Label == "Titanium")
            hostPickupMarker = true;
    }
    if (hostBeacon && clientCreature && hostPickupMarker)
        clientReceivedWorldSnapshot = true;
};

host.StartHost("127.0.0.1");
if (string.IsNullOrWhiteSpace(host.RoomCode))
{
    Console.Error.WriteLine("Host did not generate a room code.");
    return 1;
}

client.StartClient("127.0.0.1", host.RoomCode);
secondClient.StartClient("127.0.0.1", host.RoomCode);
var timer = Stopwatch.StartNew();
bool clientPoseSent = false;
bool hostPoseSent = false;
bool clientSightingsSent = false;
bool worldSnapshotSent = false;
bool entityStateSent = false;
bool interactionSent = false;
bool pickupEntityPublished = false;
bool clientAnimationSent = false;
bool hostAnimationSent = false;
bool clientAnimationTriggerSent = false;
bool hostAnimationTriggerSent = false;
bool clientInventorySnapshotSent = false;

while (timer.Elapsed < TimeSpan.FromSeconds(8))
{
    host.PollEvents();
    client.PollEvents();
    secondClient.PollEvents();

    if (clientConnected && !clientInventorySnapshotSent)
    {
        var clientInventory = new PlayerInventorySnapshot(12, new[]
        {
            new InventoryStack(1, "Titanium", 3),
            new InventoryStack(6, "Copper", 1)
        });
        client.SendLocalPrivateInventorySnapshot(clientInventory);
        clientInventorySnapshotSent = true;
    }

    if (clientConnected && !clientAnimationSent)
    {
        client.SendLocalAnimationState(animationSnapshot);
        clientAnimationSent = true;
    }

    if (clientConnected && secondClientConnected && !clientAnimationTriggerSent)
    {
        client.SendLocalAnimationTrigger(animationTrigger);
        clientAnimationTriggerSent = true;
    }

    if (clientConnected && secondClientConnected && !hostAnimationTriggerSent)
    {
        host.PublishLocalAnimationTrigger(new PlayerAnimationTriggerEvent(2, 808));
        hostAnimationTriggerSent = true;
    }

    if (clientConnected && !hostAnimationSent)
    {
        host.PublishLocalAnimationState(new PlayerAnimationSnapshot(9, new[]
        {
            new PlayerAnimationParameter(0, 101, PlayerAnimationParameterKind.Float, 0.25f, 0, false),
            new PlayerAnimationParameter(0, 102, PlayerAnimationParameterKind.Integer, 0f, 1, false),
            new PlayerAnimationParameter(1, 201, PlayerAnimationParameterKind.Boolean, 0f, 0, false)
        }));
        hostAnimationSent = true;
    }

    if (clientConnected && !entityStateSent)
    {
        host.PublishEntityState(new ReplicatedEntityState(
            0xAABBCCDDUL, ReplicatedEntityKind.Creature, ReplicatedEntityOperation.Spawn, 1,
            1f, 2f, 3f, 45f, 0f, 0f, 0f, 0f, 0f, 3, 0, "swimming"));
        entityStateSent = true;
    }

    if (clientConnected && !inventoryActionSent)
    {
        client.SendInventoryActionRequest(new InventoryActionRequest(
            InventoryAction.Move, 1, 4, "Titanium", 3));
        inventoryActionSent = true;
    }

    if (clientReceivedPrivateInventory && !invalidInventoryActionSent)
    {
        // Slot 6 contains Copper, not Titanium: host must discard this forged intent.
        client.SendInventoryActionRequest(new InventoryActionRequest(
            InventoryAction.Drop, 6, -1, "Titanium", 1));
        invalidInventoryActionSent = true;
    }

    if (clientReceivedPrivateInventory && !worldDropRequestSent)
    {
        client.SendWorldDropRequest(new WorldDropRequest(1, "Titanium", 2f, 3f, 4f, 90f));
        worldDropRequestSent = true;
    }

    if (worldDropRequestSent && !duplicateWorldDropRequestSent)
    {
        // Reusing a request ID must not consume a second copy.
        client.SendWorldDropRequest(new WorldDropRequest(1, "Titanium", 2f, 3f, 4f, 90f));
        duplicateWorldDropRequestSent = true;
    }

    if (clientConnected && !pickupEntityPublished)
    {
        host.PublishEntityState(new ReplicatedEntityState(
            0x1122334455667788UL, ReplicatedEntityKind.Item, ReplicatedEntityOperation.Spawn, 1,
            4f, 5f, 6f, 0f, 0f, 0f, 0f, 0f, 0f, 0, 0, "test-pickup"));
        pickupEntityPublished = true;
    }

    if (pickupEntitySpawned && !pickupRequestSent)
    {
        client.SendWorldPickupRequest(new WorldPickupRequest(1, 0x1122334455667788UL));
        pickupRequestSent = true;
    }

    if (secondClientPickupEntitySpawned && !secondPickupRequestSent)
    {
        secondClient.SendWorldPickupRequest(new WorldPickupRequest(2, 0x1122334455667788UL));
        secondPickupRequestSent = true;
    }

    if (clientConnected && !interactionSent)
    {
        client.SendEntityInteractionRequest(new EntityInteractionRequest(0xAABBCCDDUL, 12, "scan"));
        interactionSent = true;
    }

    if (clientConnected && !clientPoseSent)
    {
        client.SendLocalPose(1.25f, 2.5f, 3.75f, 45f, 1.5f, 2.5f, 3.5f);
        clientPoseSent = true;
    }

    if (clientConnected && !clientSightingsSent)
    {
        client.SendClientWorldSightings(new[]
        {
            new WorldObjectSnapshot(0, 7, WorldObjectKind.Beacon, "Friend Beacon", 3f, 4f, 5f, 0f),
            new WorldObjectSnapshot(0, 8, WorldObjectKind.Creature, "Reefback", 6f, 7f, 8f, 10f)
        });
        clientSightingsSent = true;
    }

    if (hostReceivedCreatureSighting && !worldSnapshotSent)
    {
        host.BroadcastWorldSnapshot(new[]
        {
            new WorldObjectSnapshot(-1, 42, WorldObjectKind.Beacon, "Test Beacon", 12.5f, 4f, -8f, 0f),
            new WorldObjectSnapshot(-1, 43, WorldObjectKind.Item, "Titanium", 14f, 4f, -9f, 0f)
        });
        worldSnapshotSent = true;
    }

    if (hostReceivedClientPose && !hostPoseSent)
    {
        host.SendLocalPose(10f, 20f, 30f, 90f, 4f, 5f, 6f);
        hostPoseSent = true;
    }

    if (hostReceivedClientPose && hostReceivedClientMotion && clientReceivedHostPose &&
        clientReceivedHostMotion && clientReceivedWorldSnapshot && hostReceivedCreatureSighting &&
        clientReceivedReplicatedEntity && hostReceivedInteractionRequest &&
        hostReceivedPickupRequest && clientReceivedPickupGrant && pickupCommitConfirmed && clientReceivedPickupDespawn &&
        secondClientConnected && clientReceivedPrivateInventory && !secondClientReceivedPrivateInventory &&
        !secondClientReceivedPickupGrant && secondClientReceivedPickupDespawn &&
        secondClientReceivedPickupRejected && hostStoredClientPrivateInventory &&
        hostReceivedClientAnimation && clientReceivedHostAnimation && secondClientReceivedClientAnimation &&
        hostReceivedClientAnimationTrigger && clientReceivedHostAnimationTrigger &&
        secondClientReceivedClientAnimationTrigger)
        break;

    Thread.Sleep(5);
}

if (!hostReceivedClientPose)
{
    Console.Error.WriteLine("Host did not receive the client's player pose.");
    return 2;
}

if (!hostReceivedClientMotion)
{
    Console.Error.WriteLine("Host did not receive the client's locomotion velocity.");
    return 8;
}

if (!clientReceivedHostMotion)
{
    Console.Error.WriteLine("Client did not receive the host's locomotion velocity.");
    return 9;
}

if (!clientReceivedHostPose)
{
    Console.Error.WriteLine("Client did not receive the host's player pose.");
    return 3;
}

if (!clientReceivedWorldSnapshot)
{
    Console.Error.WriteLine("Client did not receive the host's shared world snapshot.");
    return 4;
}

if (!hostReceivedCreatureSighting)
{
    Console.Error.WriteLine("Host did not receive the client's creature sighting.");
    return 5;
}

if (!clientReceivedReplicatedEntity)
{
    Console.Error.WriteLine("Client did not receive the host-authoritative entity spawn state.");
    return 6;
}

if (!hostReceivedInteractionRequest)
{
    Console.Error.WriteLine("Host did not receive the client's entity interaction request.");
    return 7;
}

if (!hostReceivedPickupRequest || !clientReceivedPickupGrant || !pickupCommitConfirmed || !clientReceivedPickupDespawn ||
    secondClientReceivedPickupGrant || !secondClientReceivedPickupDespawn)
{
    Console.Error.WriteLine("Owner-only host-validated pickup grant or shared world despawn failed.");
    return 18;
}

if (!clientReceivedPrivateInventory || secondClientReceivedPrivateInventory)
{
    Console.Error.WriteLine("Private inventory snapshot was not delivered exclusively to its owner.");
    return 19;
}
if (!hostStoredClientPrivateInventory)
{
    Console.Error.WriteLine("Host did not receive and store the client's owner-only inventory snapshot.");
    return 23;
}

if (acceptedInventoryActionCount != 1 || !invalidInventoryActionSent)
{
    Console.Error.WriteLine("Host did not enforce owner snapshot slot/TechType validation for inventory actions.");
    return 32;
}

if (acceptedWorldDropCount != 1 || !duplicateWorldDropRequestSent)
{
    Console.Error.WriteLine("Host did not validate and deduplicate the world drop request.");
    return 33;
}

if (clientPeerId < 0 || !host.CanPeerReceivePickup(clientPeerId))
{
    Console.Error.WriteLine("Host incorrectly rejected a client with free main inventory capacity.");
    return 26;
}

client.SendLocalPrivateInventorySnapshot(new PlayerInventorySnapshot(13, new[]
{
    new InventoryStack(0, "LargeLocker", 1, 2, 2)
}, 4));
var fullInventoryTimer = Stopwatch.StartNew();
while (fullInventoryTimer.Elapsed < TimeSpan.FromSeconds(2) && !hostStoredFullClientInventory)
{
    host.PollEvents();
    client.PollEvents();
    secondClient.PollEvents();
    Thread.Sleep(5);
}
if (!hostStoredFullClientInventory || host.CanPeerReceivePickup(clientPeerId))
{
    Console.Error.WriteLine("Host did not reject pickup when a 2x2 item occupied all four main inventory cells.");
    return 27;
}

if (!hostReceivedClientAnimation || !clientReceivedHostAnimation || !secondClientReceivedClientAnimation)
{
    Console.Error.WriteLine("Player Animator parameters were not captured, relayed, or replayed to a late-joining peer.");
    return 22;
}
if (!secondClientReceivedPickupRejected || secondClientReceivedPickupGrant)
{
    Console.Error.WriteLine("A second player was not explicitly rejected when racing for an already-claimed world pickup.");
    return 31;
}
if (!hostReceivedClientAnimationTrigger || !clientReceivedHostAnimationTrigger ||
    !secondClientReceivedClientAnimationTrigger)
{
    Console.Error.WriteLine("One-shot Animator triggers were not relayed reliably to the connected players.");
    return 30;
}

client.Stop();
var disconnectTimer = Stopwatch.StartNew();
while (disconnectTimer.Elapsed < TimeSpan.FromSeconds(3) && !hostObservedPeerDeparture)
{
    host.PollEvents();
    Thread.Sleep(5);
}
if (!hostObservedPeerDeparture)
{
    Console.Error.WriteLine("Host did not receive remote player departure.");
    return 10;
}

var reconnectTimer = Stopwatch.StartNew();
while (reconnectTimer.Elapsed < TimeSpan.FromSeconds(3) && !secondClientConnected)
{
    host.PollEvents();
    secondClient.PollEvents();
    Thread.Sleep(5);
}
if (!secondClientConnected)
{
    Console.Error.WriteLine("Second client could not connect for disconnect test.");
    return 11;
}

host.Stop();
var hostLossTimer = Stopwatch.StartNew();
while (hostLossTimer.Elapsed < TimeSpan.FromSeconds(3) && !secondClientObservedHostLoss)
{
    secondClient.PollEvents();
    Thread.Sleep(5);
}
if (!secondClientObservedHostLoss)
{
    Console.Error.WriteLine("Client did not receive host disconnect notification.");
    return 12;
}

Console.WriteLine("PASS: lobby, pose/velocity relay, Animator parameter and trigger relay, owner-only inventory snapshots and capacity checks, two-phase owner-authorized pickup commit, shared item despawn, duplicate-pickup rejection, and disconnect cleanup.");
return 0;
