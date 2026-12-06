using System;
using System.Collections.Generic;

namespace SubnauticaTogether.Network;

/// <summary>
/// Maps process-local Unity instance IDs to host-issued network IDs.
/// A complete scan is required to produce despawns safely.
/// </summary>
public sealed class WorldEntityTracker
{
    private sealed class Entry
    {
        public ulong NetworkId;
        public uint Sequence;
        public ReplicatedEntityKind Kind;
        public string Label = string.Empty;
        public float X, Y, Z, Yaw;
    }

    private readonly NetworkEntityIdAllocator _ids = new();
    private readonly Dictionary<int, Entry> _entries = new();

    public int Count => _entries.Count;

    public ReplicatedEntityState Observe(int localInstanceId, ReplicatedEntityKind kind,
        string label, float x, float y, float z, float yaw)
    {
        if (kind != ReplicatedEntityKind.Creature &&
            kind != ReplicatedEntityKind.Item &&
            kind != ReplicatedEntityKind.Beacon &&
            kind != ReplicatedEntityKind.WorldResource &&
            kind != ReplicatedEntityKind.Interactable)
            throw new ArgumentOutOfRangeException(nameof(kind));

        label ??= string.Empty;
        if (label.Length > ReplicatedEntityState.MaximumPayloadLength)
            label = label.Substring(0, ReplicatedEntityState.MaximumPayloadLength);

        bool isNew = !_entries.TryGetValue(localInstanceId, out Entry? entry) || entry.Kind != kind;
        if (isNew)
        {
            entry = new Entry { NetworkId = _ids.Next(), Kind = kind, Sequence = 0 };
            _entries[localInstanceId] = entry;
        }

        entry!.Sequence++;
        entry.Label = label;
        entry.X = x; entry.Y = y; entry.Z = z; entry.Yaw = yaw;

        return new ReplicatedEntityState(entry.NetworkId, entry.Kind,
            isNew ? ReplicatedEntityOperation.Spawn : ReplicatedEntityOperation.State,
            entry.Sequence, x, y, z, yaw, 0f, 0f, 0f, 0f, 0f,
            0, 0, label);
    }

    /// <summary>Ends a full scan and returns despawns for entities no longer present.</summary>
    public List<ReplicatedEntityState> CompleteScan(ISet<int> seenLocalIds)
    {
        if (seenLocalIds == null) throw new ArgumentNullException(nameof(seenLocalIds));
        var despawns = new List<ReplicatedEntityState>();
        var stale = new List<int>();

        foreach (KeyValuePair<int, Entry> pair in _entries)
        {
            if (seenLocalIds.Contains(pair.Key)) continue;
            Entry entry = pair.Value;
            entry.Sequence++;
            despawns.Add(new ReplicatedEntityState(entry.NetworkId, entry.Kind,
                ReplicatedEntityOperation.Despawn, entry.Sequence,
                entry.X, entry.Y, entry.Z, entry.Yaw, 0f, 0f, 0f, 0f, 0f,
                0, 0, entry.Label));
            stale.Add(pair.Key);
        }

        foreach (int localId in stale) _entries.Remove(localId);
        return despawns;
    }

    public void Reset() => _entries.Clear();
}
