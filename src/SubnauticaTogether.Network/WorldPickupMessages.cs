using System;

namespace SubnauticaTogether.Network;

/// <summary>
/// A client request to collect a host-tracked world item. It intentionally contains
/// no TechType or amount: those values must come from the host's actual Pickupable.
/// </summary>
public sealed class WorldPickupRequest
{
    public ulong RequestId { get; }
    public ulong NetworkId { get; }

    public WorldPickupRequest(ulong requestId, ulong networkId)
    {
        if (requestId == 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        if (networkId == 0) throw new ArgumentOutOfRangeException(nameof(networkId));
        RequestId = requestId;
        NetworkId = networkId;
    }
}

/// <summary>
/// A host response addressed only to the requesting player. A rejected response
/// always carries TechType=-1 and Amount=0; accepted values are host-validated.
/// </summary>
public sealed class WorldPickupResult
{
    public ulong RequestId { get; }
    public ulong NetworkId { get; }
    public bool Accepted { get; }
    public int TechTypeId { get; }
    public int Amount { get; }

    public WorldPickupResult(ulong requestId, ulong networkId, bool accepted,
        int techTypeId, int amount)
    {
        if (requestId == 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        if (networkId == 0) throw new ArgumentOutOfRangeException(nameof(networkId));
        if (accepted && (techTypeId < 0 || amount <= 0 || amount > 255))
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (!accepted && (techTypeId != -1 || amount != 0))
            throw new ArgumentException("Rejected pickup results cannot grant an item.");

        RequestId = requestId;
        NetworkId = networkId;
        Accepted = accepted;
        TechTypeId = techTypeId;
        Amount = amount;
    }
}
