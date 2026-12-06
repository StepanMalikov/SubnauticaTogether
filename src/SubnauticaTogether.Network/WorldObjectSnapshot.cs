using System;

namespace SubnauticaTogether.Network;

public enum WorldObjectKind : byte
{
    Beacon = 1,
    Creature = 2,
    Item = 3
}

/// <summary>
/// A lightweight network representation of a world object. This is a marker/sighting,
/// not a replicated gameplay entity with AI, health, physics, or interactions.
/// </summary>
public sealed class WorldObjectSnapshot
{
    public int OwnerId { get; set; }
    public int ObjectId { get; set; }
    public WorldObjectKind Kind { get; set; }
    public string Label { get; set; } = string.Empty;
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }

    public WorldObjectSnapshot() { }

    public WorldObjectSnapshot(int ownerId, int objectId, WorldObjectKind kind, string label,
        float x, float y, float z, float yaw)
    {
        OwnerId = ownerId;
        ObjectId = objectId;
        Kind = kind;
        Label = label ?? string.Empty;
        X = x;
        Y = y;
        Z = z;
        Yaw = yaw;
    }
}
