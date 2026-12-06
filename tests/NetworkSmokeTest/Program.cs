using System.Diagnostics;
using SubnauticaTogether.Network;

using var host = new LobbyNetwork();
using var client = new LobbyNetwork();

bool clientConnected = false;
bool hostReceivedClientPose = false;
bool clientReceivedHostPose = false;
bool clientReceivedWorldSnapshot = false;
bool hostReceivedCreatureSighting = false;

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
    foreach (WorldObjectSnapshot item in snapshot)
    {
        if (item.Kind == WorldObjectKind.Beacon && item.Label == "Test Beacon" &&
            item.ObjectId == 42 && Math.Abs(item.X - 12.5f) < 0.01f)
            hostBeacon = true;
        if (item.Kind == WorldObjectKind.Creature && item.Label == "Reefback")
            clientCreature = true;
    }
    if (hostBeacon && clientCreature)
        clientReceivedWorldSnapshot = true;
};

host.StartHost("127.0.0.1");
if (string.IsNullOrWhiteSpace(host.RoomCode))
{
    Console.Error.WriteLine("Host did not generate a room code.");
    return 1;
}

client.StartClient("127.0.0.1", host.RoomCode);
var timer = Stopwatch.StartNew();
bool clientPoseSent = false;
bool hostPoseSent = false;
bool clientSightingsSent = false;
bool worldSnapshotSent = false;

while (timer.Elapsed < TimeSpan.FromSeconds(8))
{
    host.PollEvents();
    client.PollEvents();

    if (clientConnected && !clientPoseSent)
    {
        client.SendLocalPose(1.25f, 2.5f, 3.75f, 45f);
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
            new WorldObjectSnapshot(-1, 42, WorldObjectKind.Beacon, "Test Beacon", 12.5f, 4f, -8f, 0f)
        });
        worldSnapshotSent = true;
    }

    if (hostReceivedClientPose && !hostPoseSent)
    {
        host.SendLocalPose(10f, 20f, 30f, 90f);
        hostPoseSent = true;
    }

    if (hostReceivedClientPose && clientReceivedHostPose && clientReceivedWorldSnapshot && hostReceivedCreatureSighting)
        break;

    Thread.Sleep(5);
}

if (!hostReceivedClientPose)
{
    Console.Error.WriteLine("Host did not receive the client's player pose.");
    return 2;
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

Console.WriteLine("PASS: room handshake, bidirectional pose relay, and shared world sightings in both directions.");
return 0;
