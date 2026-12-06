using System;

namespace SubnauticaTogether.Network;

/// <summary>
/// Stable identity for a replicated game entity. IDs are assigned by the host and
/// must not use Unity instance IDs, which are local to one process.
/// </summary>
public enum ReplicatedEntityKind : byte
{
    Player = 1,
    Creature = 2,
    Item = 3,
    Beacon = 4,
    BasePiece = 5,
    Furniture = 6,
    Vehicle = 7,
    WorldResource = 8,
    Interactable = 9
}

public enum ReplicatedEntityOperation : byte
{
    Spawn = 1,
    State = 2,
    Despawn = 3
}

/// <summary>
/// Host-authoritative entity snapshot. Payload is a bounded, versioned game-specific
/// state blob; it is not executable code and must be validated by the game adapter.
/// </summary>
public sealed class ReplicatedEntityState
{
    public const int MaximumPayloadLength = 256;

    public ulong NetworkId { get; }
    public ReplicatedEntityKind Kind { get; }
    public ReplicatedEntityOperation Operation { get; }
    public uint Sequence { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }
    public float Yaw { get; }
    public float Pitch { get; }
    public float Roll { get; }
    public float VelocityX { get; }
    public float VelocityY { get; }
    public float VelocityZ { get; }
    public ushort AnimationState { get; }
    public uint StateFlags { get; }
    public string Payload { get; }

    public ReplicatedEntityState(
        ulong networkId,
        ReplicatedEntityKind kind,
        ReplicatedEntityOperation operation,
        uint sequence,
        float x, float y, float z,
        float yaw, float pitch, float roll,
        float velocityX, float velocityY, float velocityZ,
        ushort animationState,
        uint stateFlags,
        string payload)
    {
        if (networkId == 0) throw new ArgumentOutOfRangeException(nameof(networkId));
        if (!IsValidKind(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        if (!IsValidOperation(operation)) throw new ArgumentOutOfRangeException(nameof(operation));
        if (!Finite(x) || !Finite(y) || !Finite(z) ||
            !Finite(yaw) || !Finite(pitch) || !Finite(roll) ||
            !Finite(velocityX) || !Finite(velocityY) || !Finite(velocityZ))
            throw new ArgumentException("Entity transform contains a non-finite value.");
        payload ??= string.Empty;
        if (payload.Length > MaximumPayloadLength)
            throw new ArgumentOutOfRangeException(nameof(payload), "Entity payload is too long.");

        NetworkId = networkId;
        Kind = kind;
        Operation = operation;
        Sequence = sequence;
        X = x; Y = y; Z = z;
        Yaw = yaw; Pitch = pitch; Roll = roll;
        VelocityX = velocityX; VelocityY = velocityY; VelocityZ = velocityZ;
        AnimationState = animationState;
        StateFlags = stateFlags;
        Payload = payload;
    }

    public static bool IsValidKind(ReplicatedEntityKind kind) =>
        kind >= ReplicatedEntityKind.Player && kind <= ReplicatedEntityKind.Interactable;

    public static bool IsValidOperation(ReplicatedEntityOperation operation) =>
        operation >= ReplicatedEntityOperation.Spawn && operation <= ReplicatedEntityOperation.Despawn;

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}

/// <summary>
/// A request from a client to interact with a host-owned entity. The host must
/// validate range, permissions, current entity state and action before applying it.
/// </summary>
public sealed class EntityInteractionRequest
{
    public ulong NetworkId { get; }
    public ushort ActionId { get; }
    public string Payload { get; }

    public EntityInteractionRequest(ulong networkId, ushort actionId, string payload)
    {
        if (networkId == 0) throw new ArgumentOutOfRangeException(nameof(networkId));
        payload ??= string.Empty;
        if (payload.Length > ReplicatedEntityState.MaximumPayloadLength)
            throw new ArgumentOutOfRangeException(nameof(payload));
        NetworkId = networkId;
        ActionId = actionId;
        Payload = payload;
    }
}
