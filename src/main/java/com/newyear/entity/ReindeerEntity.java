package com.newyear.entity;

import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.animal.equine.Horse;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.Level;

/**
 * The networked, rideable reindeer mount. It reuses Minecraft's horse controls,
 * taming, saddle slots, breeding and passenger synchronization.
 */
public final class ReindeerEntity extends Horse {
    public ReindeerEntity(EntityType<? extends Horse> type, Level level) {
        super(type, level);
    }

    @Override
    public boolean isFood(ItemStack stack) {
        return stack.is(Items.CARROT)
                || stack.is(Items.GOLDEN_CARROT)
                || stack.is(Items.SWEET_BERRIES)
                || super.isFood(stack);
    }
}
