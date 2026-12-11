package com.newyear.menu;

import net.minecraft.world.Container;
import net.minecraft.world.SimpleContainer;
import net.minecraft.world.entity.player.Inventory;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.inventory.AbstractContainerMenu;
import net.minecraft.world.inventory.Slot;
import net.minecraft.world.item.ItemStack;

/** Nine-slot gift inventory with normal shift-click transfer rules. */
public final class GiftBoxMenu extends AbstractContainerMenu {
    private static final int CONTAINER_SLOTS = 9;
    private static final int CONTAINER_START = 0;
    private static final int CONTAINER_END = CONTAINER_SLOTS;
    private static final int PLAYER_START = CONTAINER_END;
    private static final int PLAYER_END = PLAYER_START + Inventory.INVENTORY_SIZE;
    private static final int CONTAINER_X = 62;
    private static final int CONTAINER_Y = 17;
    private static final int PLAYER_X = 8;
    private static final int PLAYER_Y = 84;

    private final Container container;

    /** Client-side constructor. The server supplies the actual block inventory. */
    public GiftBoxMenu(int containerId, Inventory inventory) {
        this(containerId, inventory, new SimpleContainer(CONTAINER_SLOTS));
    }

    public GiftBoxMenu(int containerId, Inventory inventory, Container container) {
        super(ModMenuTypes.GIFT_BOX, containerId);
        checkContainerSize(container, CONTAINER_SLOTS);
        this.container = container;
        container.startOpen(inventory.player);

        for (int row = 0; row < 3; row++) {
            for (int column = 0; column < 3; column++) {
                int slot = column + row * 3;
                addSlot(new Slot(container, slot,
                        CONTAINER_X + column * SLOT_SIZE,
                        CONTAINER_Y + row * SLOT_SIZE));
            }
        }

        addStandardInventorySlots(inventory, PLAYER_X, PLAYER_Y);
    }

    @Override
    public ItemStack quickMoveStack(Player player, int slotIndex) {
        Slot slot = slots.get(slotIndex);
        if (!slot.hasItem()) return ItemStack.EMPTY;

        ItemStack stack = slot.getItem();
        ItemStack original = stack.copy();

        if (slotIndex < CONTAINER_END) {
            if (!moveItemStackTo(stack, PLAYER_START, PLAYER_END, true)) {
                return ItemStack.EMPTY;
            }
        } else if (!moveItemStackTo(stack, CONTAINER_START, CONTAINER_END, false)) {
            return ItemStack.EMPTY;
        }

        if (stack.isEmpty()) {
            slot.setByPlayer(ItemStack.EMPTY);
        } else {
            slot.setChanged();
        }
        return original;
    }

    @Override
    public boolean stillValid(Player player) {
        return container.stillValid(player);
    }

    @Override
    public void removed(Player player) {
        super.removed(player);
        container.stopOpen(player);
    }
}
