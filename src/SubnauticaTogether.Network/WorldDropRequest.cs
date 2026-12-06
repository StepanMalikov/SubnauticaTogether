using System;

namespace SubnauticaTogether.Network;

/// <summary>
/// A client's report that its native Pickupable.Drop operation completed.
/// The host validates ownership and proximity before publishing the world item.
/// </summary>
public sealed class WorldDropRequest
{
    public const int MaximumTechTypeLength = 64;

    public ulong RequestId { get; }
    public string TechType { get; }
    public float X { get; }
    public float Y { get; }
    public float Z { get; }
    public float Yaw { get; }

    public WorldDropRequest(ulong requestId, string techType, float x, float y, float z, float yaw)
    {
        if (requestId == 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        if (string.IsNullOrWhiteSpace(techType) || techType.Length > MaximumTechTypeLength)
            throw new ArgumentException("TechType must be a non-empty bounded identifier.", nameof(techType));
        if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(yaw))
            throw new ArgumentException("Drop transform contains a non-finite value.");
        RequestId = requestId;
        TechType = techType;
        X = x; Y = y; Z = z; Yaw = yaw;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
