package com.newyear.entity;

import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;

/** A slowly descending gift item with a lightweight snowfall trail. */
public final class ParachuteGiftEntity extends ItemEntity {
    private int age;

    public ParachuteGiftEntity(Level level, double x, double y, double z, ItemStack stack) {
        super(level, x, y, z, stack);
        setDefaultPickUpDelay();
    }

    private boolean hasSolidGroundBelow() {
        return level().getBlockState(blockPosition().below()).isSolidRender();
    }

    @Override
    public void tick() {
        super.tick();
        age++;
        if (!hasSolidGroundBelow()) {
            var velocity = getDeltaMovement();
            setDeltaMovement(velocity.x * 0.985, Math.max(-0.065, velocity.y), velocity.z * 0.985);
        }
        if (level() instanceof ServerLevel serverLevel && age % 4 == 0 && !hasSolidGroundBelow()) {
            serverLevel.sendParticles(ParticleTypes.SNOWFLAKE,
                    getX(), getY() + 0.15, getZ(),
                    2, 0.12, 0.08, 0.12, 0.008);
        }
    }
}
