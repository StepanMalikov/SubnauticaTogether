package com.newyear.block.entity;

import com.newyear.block.StockingBlock;
import com.newyear.container.ImplementedContainer;
import net.minecraft.core.BlockPos;
import net.minecraft.core.NonNullList;
import net.minecraft.world.Container;
import net.minecraft.world.ContainerHelper;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.storage.ValueInput;
import net.minecraft.world.level.storage.ValueOutput;

/** Stores the actual stocking contents so loot survives chunk unloads and restarts. */
public final class StockingBlockEntity extends BlockEntity implements ImplementedContainer {
    private final NonNullList<ItemStack> items = NonNullList.withSize(1, ItemStack.EMPTY);

    public StockingBlockEntity(BlockPos pos, BlockState state) {
        super(ModBlockEntities.STOCKING, pos, state);
    }

    @Override
    public NonNullList<ItemStack> getItems() {
        return items;
    }

    @Override
    protected void saveAdditional(ValueOutput output) {
        super.saveAdditional(output);
        ContainerHelper.saveAllItems(output, items);
    }

    @Override
    protected void loadAdditional(ValueInput input) {
        super.loadAdditional(input);
        ContainerHelper.loadAllItems(input, items);
    }

    @Override
    public void setChanged() {
        super.setChanged();
        if (getLevel() != null) {
            getLevel().sendBlockUpdated(getBlockPos(), getBlockState(), getBlockState(), 3);
        }
    }

    @Override
    public boolean stillValid(Player player) {
        return Container.stillValidBlockEntity(this, player);
    }

    public boolean fillDaily(Level level) {
        if (!isEmpty()) return false;
        setItem(0, StockingBlock.chooseReward(level));
        return true;
    }

    public boolean fillBonus(ItemStack stack) {
        if (!isEmpty() || stack.isEmpty()) return false;
        setItem(0, stack.copy());
        return true;
    }

    public ItemStack takeReward() {
        ItemStack reward = removeItemNoUpdate(0);
        setChanged();
        return reward;
    }
}
