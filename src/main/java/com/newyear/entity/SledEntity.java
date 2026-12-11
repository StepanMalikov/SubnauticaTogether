package com.newyear.entity;

import java.util.function.Supplier;

import com.newyear.registry.ModContent;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.vehicle.boat.Boat;
import net.minecraft.world.item.Item;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Blocks;

/**
 * A two-passenger sled built on the boat vehicle controller. It retains the
 * vanilla client/server passenger movement protocol, but glides over snow and ice.
 */
public final class SledEntity extends Boat {
    public SledEntity(EntityType<? extends Boat> type, Level level) {
        super(type, level, () -> ModContent.item("sled"));
    }

    @Override
    public float getGroundFriction() {
        var floor = level().getBlockState(blockPosition().below());
        if (floor.is(Blocks.SNOW)
                || floor.is(Blocks.SNOW_BLOCK)
                || floor.is(Blocks.POWDER_SNOW)
                || floor.is(Blocks.ICE)
                || floor.is(Blocks.PACKED_ICE)
                || floor.is(Blocks.BLUE_ICE)) {
            return 0.985F;
        }
        return super.getGroundFriction();
    }
}
