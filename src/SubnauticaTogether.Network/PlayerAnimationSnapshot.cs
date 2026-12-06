using System;
using System.Collections.Generic;

namespace SubnauticaTogether.Network;

public enum PlayerAnimationParameterKind : byte
{
    Float = 1,
    Integer = 2,
    Boolean = 3
}

/// <summary>
/// A single Animator parameter value. Animator indices refer to the order of
/// Animator components below the player's body hierarchy on matching game builds.
/// Trigger parameters are intentionally excluded because they are transient events.
/// </summary>
public sealed class PlayerAnimationParameter
{
    public byte AnimatorIndex { get; }
    public int NameHash { get; }
    public PlayerAnimationParameterKind Kind { get; }
    public float FloatValue { get; }
    public int IntegerValue { get; }
    public bool BooleanValue { get; }

    public PlayerAnimationParameter(byte animatorIndex, int nameHash,
        PlayerAnimationParameterKind kind, float floatValue, int integerValue, bool booleanValue)
    {
        if (animatorIndex >= PlayerAnimationSnapshot.MaximumAnimators)
            throw new ArgumentOutOfRangeException(nameof(animatorIndex));
        if (kind < PlayerAnimationParameterKind.Float || kind > PlayerAnimationParameterKind.Boolean)
            throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind == PlayerAnimationParameterKind.Float &&
            (float.IsNaN(floatValue) || float.IsInfinity(floatValue) || Math.Abs(floatValue) > 10000f))
            throw new ArgumentOutOfRangeException(nameof(floatValue));

        AnimatorIndex = animatorIndex;
        NameHash = nameHash;
        Kind = kind;
        FloatValue = floatValue;
        IntegerValue = integerValue;
        BooleanValue = booleanValue;
    }
}

/// <summary>
/// Bounded snapshot of high-level Animator parameters for one player.
/// Values are keyed by Unity's Animator parameter hash so no game-specific names
/// or executable state need to cross the network.
/// </summary>
public sealed class PlayerAnimationTriggerEvent
{
    public byte AnimatorIndex { get; }
    public int NameHash { get; }

    public PlayerAnimationTriggerEvent(byte animatorIndex, int nameHash)
    {
        if (animatorIndex >= PlayerAnimationSnapshot.MaximumAnimators)
            throw new ArgumentOutOfRangeException(nameof(animatorIndex));
        if (nameHash == 0) throw new ArgumentOutOfRangeException(nameof(nameHash));
        AnimatorIndex = animatorIndex;
        NameHash = nameHash;
    }
}

public sealed class PlayerAnimationSnapshot
{
    public const int MaximumAnimators = 8;
    public const int MaximumParameters = 64;

    private readonly List<PlayerAnimationParameter> _parameters;
    public uint Sequence { get; }
    public IReadOnlyList<PlayerAnimationParameter> Parameters => _parameters;

    public PlayerAnimationSnapshot(uint sequence, IReadOnlyList<PlayerAnimationParameter> parameters)
    {
        if (parameters == null) throw new ArgumentNullException(nameof(parameters));
        if (parameters.Count > MaximumParameters)
            throw new ArgumentOutOfRangeException(nameof(parameters));

        var keys = new HashSet<long>();
        _parameters = new List<PlayerAnimationParameter>(parameters.Count);
        foreach (PlayerAnimationParameter parameter in parameters)
        {
            if (parameter == null) throw new ArgumentException("Animation snapshot cannot contain a null parameter.", nameof(parameters));
            long key = ((long)parameter.AnimatorIndex << 32) | (uint)parameter.NameHash;
            if (!keys.Add(key))
                throw new ArgumentException("Animation snapshot contains a duplicate Animator parameter.", nameof(parameters));
            _parameters.Add(parameter);
        }
        Sequence = sequence;
    }
}
