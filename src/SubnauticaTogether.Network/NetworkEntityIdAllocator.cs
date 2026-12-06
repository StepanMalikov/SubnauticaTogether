using System;

namespace SubnauticaTogether.Network;

/// <summary>
/// Allocates IDs unique within a host session. The high 32 bits identify the session;
/// the low 32 bits are a monotonically increasing entity counter.
/// </summary>
public sealed class NetworkEntityIdAllocator
{
    private readonly uint _sessionPrefix;
    private uint _counter;

    public NetworkEntityIdAllocator()
    {
        byte[] bytes = Guid.NewGuid().ToByteArray();
        _sessionPrefix = BitConverter.ToUInt32(bytes, 0);
        if (_sessionPrefix == 0) _sessionPrefix = 1;
    }

    public ulong Next()
    {
        if (_counter == uint.MaxValue)
            throw new InvalidOperationException("The session exhausted its network entity ID space.");
        _counter++;
        ulong id = ((ulong)_sessionPrefix << 32) | _counter;
        return id == 0 ? Next() : id;
    }
}
