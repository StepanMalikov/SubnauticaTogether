package com.newyear.entity;

import com.newyear.registry.ModContent;
import com.newyear.config.NewYearConfig;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.vehicle.boat.Boat;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.phys.Vec3;

/**
 * A two-passenger sled that glides on snow and ice. A harnessed reindeer is
 * positioned ahead of the sled by the authoritative server tick.
 */
public final class SledEntity extends Boat {
    private ReindeerEntity harnessedReindeer;

    public SledEntity(EntityType<? extends Boat> type, Level level) {
        super(type, level, () -> ModContent.item("sled"));
    }

    public boolean hasHarnessedReindeer() {
        return harnessedReindeer != null && harnessedReindeer.isAlive();
    }

    public boolean harnessReindeer(ReindeerEntity reindeer) {
        if (level().isClientSide() || hasHarnessedReindeer() || reindeer == null
                || !reindeer.isAlive() || reindeer.isPassenger() || reindeer.isVehicle()
                || reindeer.level() != level()) {
            return false;
        }
        harnessedReindeer = reindeer;
        reindeer.setNoAi(true);
        reindeer.setDeltaMovement(Vec3.ZERO);
        updateHarnessedReindeer();
        return true;
    }

    public ReindeerEntity unharnessReindeer() {
        ReindeerEntity result = harnessedReindeer;
        harnessedReindeer = null;
        if (result != null && result.isAlive()) {
            result.setNoAi(false);
            result.setDeltaMovement(Vec3.ZERO);
        }
        return result;
    }

    @Override
    public void tick() {
        super.tick();
        if (!level().isClientSide() && harnessedReindeer != null) {
            if (!harnessedReindeer.isAlive() || harnessedReindeer.level() != level()) {
                unharnessReindeer();
            } else {
                updateHarnessedReindeer();
                long timeOfDay = Math.floorMod(level().getDefaultClockTime(), 24_000L);
                if (NewYearConfig.CLIENT.enableNightSleighBells
                        && timeOfDay >= 13_000L && timeOfDay < 23_000L
                        && level().getGameTime() % 100L == 0L
                        && getDeltaMovement().horizontalDistanceSqr() > 0.0025) {
                    level().playSound(null, blockPosition(), SoundEvents.BELL_BLOCK,
                            SoundSource.NEUTRAL, 0.45F, 0.9F + level().getRandom().nextFloat() * 0.3F);
                }
            }
        }
    }

    private void updateHarnessedReindeer() {
        if (harnessedReindeer == null) return;
        double radians = Math.toRadians(getYRot());
        double forwardX = -Math.sin(radians);
        double forwardZ = Math.cos(radians);
        harnessedReindeer.setPos(
                getX() + forwardX * 1.65,
                getY() + 0.05,
                getZ() + forwardZ * 1.65
        );
        harnessedReindeer.setYRot(getYRot());
        harnessedReindeer.setYBodyRot(getYRot());
        harnessedReindeer.setYHeadRot(getYRot());
        harnessedReindeer.setDeltaMovement(getDeltaMovement());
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
