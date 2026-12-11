package com.newyear.entity;

import com.newyear.config.NewYearConfig;
import com.newyear.registry.ModContent;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.item.ItemEntity;
import net.minecraft.world.entity.vehicle.boat.Boat;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;
import net.minecraft.world.phys.Vec3;

/**
 * Server-controlled seasonal flyby. It uses a boat model for now, but its
 * motion and gift drops are authoritative and synchronized through entity tracking.
 */
public final class SantaSleighEntity extends Boat {
    private Vec3 flightVelocity = Vec3.ZERO;
    private int flightAge;
    private int flightDuration;
    private int giftsRemaining;
    private boolean flybyConfigured;

    public SantaSleighEntity(EntityType<? extends Boat> type, Level level) {
        super(type, level, () -> ModContent.item("sled"));
        setNoGravity(true);
    }

    public void beginFlyby(Vec3 velocity, int durationTicks, int giftDrops) {
        flightVelocity = velocity;
        flightDuration = Math.max(100, durationTicks);
        giftsRemaining = Math.max(0, giftDrops);
        flightAge = 0;
        flybyConfigured = true;
        setNoGravity(true);
        setDeltaMovement(velocity);
    }

    @Override
    public void tick() {
        super.tick();
        if (level().isClientSide() || !flybyConfigured) return;

        flightAge++;
        setNoGravity(true);
        setDeltaMovement(flightVelocity);
        setPos(getX() + flightVelocity.x, getY() + flightVelocity.y, getZ() + flightVelocity.z);

        if (giftsRemaining > 0 && flightAge % 80 == 0) {
            dropGift();
            giftsRemaining--;
        }

        if (flightAge >= flightDuration) {
            discard();
        }
    }

    private void dropGift() {
        var giftItem = ModContent.item("gift_box");
        if (giftItem == null) return;

        ItemEntity gift = new ItemEntity(level(), getX(), getY() - 0.8, getZ(), new ItemStack(giftItem));
        gift.setDefaultPickUpDelay();
        gift.setDeltaMovement(0.0, -0.08, 0.0);
        level().addFreshEntity(gift);
    }
}
