using System;
using System.Collections.Generic;
namespace SubnauticaTogether.Network;
public sealed class InventoryStack
{
    public const int MaximumTechTypeLength = 64;
    public const int MaximumAmount = 999;
    public int Slot { get; }
    public string TechType { get; }
    public int Amount { get; }
    public int Width { get; }
    public int Height { get; }
    public int Area => Width * Height;

    public InventoryStack(int slot, string techType, int amount, int width = 1, int height = 1)
    {
        if (slot < 0 || slot >= PlayerInventorySnapshot.MaximumSlots) throw new ArgumentOutOfRangeException(nameof(slot));
        if (string.IsNullOrWhiteSpace(techType) || techType.Length > MaximumTechTypeLength) throw new ArgumentException("TechType must be a non-empty bounded identifier.", nameof(techType));
        if (amount < 1 || amount > MaximumAmount) throw new ArgumentOutOfRangeException(nameof(amount));
        if (width < 1 || width > 8) throw new ArgumentOutOfRangeException(nameof(width));
        if (height < 1 || height > 8) throw new ArgumentOutOfRangeException(nameof(height));
        Slot = slot; TechType = techType; Amount = amount; Width = width; Height = height;
    }
}
public sealed class PlayerInventorySnapshot
{
    public const int MaximumSlots = 64;
    public const int MaximumStacks = 64;
    private readonly List<InventoryStack> _stacks;
    public uint Sequence { get; }
    /// <summary>Number of cells in the player's main inventory grid (equipment is represented after this range).</summary>
    public int Capacity { get; }
    public IReadOnlyList<InventoryStack> Stacks => _stacks;
    public PlayerInventorySnapshot(uint sequence, IReadOnlyList<InventoryStack> stacks,
        int capacity = MaximumSlots)
    {
        if (stacks == null) throw new ArgumentNullException(nameof(stacks));
        if (stacks.Count > MaximumStacks) throw new ArgumentOutOfRangeException(nameof(stacks));
        if (capacity < 1 || capacity > MaximumSlots) throw new ArgumentOutOfRangeException(nameof(capacity));
        var occupied = new HashSet<int>();
        _stacks = new List<InventoryStack>(stacks.Count);
        foreach (InventoryStack stack in stacks)
        {
            if (stack == null) throw new ArgumentException("Inventory cannot contain a null stack.", nameof(stacks));
            if (!occupied.Add(stack.Slot)) throw new ArgumentException("Inventory contains duplicate slot indices.", nameof(stacks));
            _stacks.Add(stack);
        }
        Sequence = sequence;
        Capacity = capacity;
    }
}
public enum InventoryAction : byte { Pickup = 1, Drop = 2, Use = 3, Move = 4 }
public sealed class InventoryActionRequest
{
    public InventoryAction Action { get; }
    public int Slot { get; }
    public int TargetSlot { get; }
    public string TechType { get; }
    public int Amount { get; }
    public InventoryActionRequest(InventoryAction action, int slot, int targetSlot, string techType, int amount)
    {
        if (action < InventoryAction.Pickup || action > InventoryAction.Move) throw new ArgumentOutOfRangeException(nameof(action));
        if (slot < 0 || slot >= PlayerInventorySnapshot.MaximumSlots) throw new ArgumentOutOfRangeException(nameof(slot));
        if (targetSlot < -1 || targetSlot >= PlayerInventorySnapshot.MaximumSlots) throw new ArgumentOutOfRangeException(nameof(targetSlot));
        if (string.IsNullOrWhiteSpace(techType) || techType.Length > InventoryStack.MaximumTechTypeLength) throw new ArgumentException("TechType must be a non-empty bounded identifier.", nameof(techType));
        if (amount < 1 || amount > InventoryStack.MaximumAmount) throw new ArgumentOutOfRangeException(nameof(amount));
        Action = action; Slot = slot; TargetSlot = targetSlot; TechType = techType; Amount = amount;
    }
}
