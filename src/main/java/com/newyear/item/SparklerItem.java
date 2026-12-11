package com.newyear.item;

import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;
import net.minecraft.world.phys.Vec3;

/** A one-use handheld sparkler effect. */
public final class SparklerItem extends Item {
    public SparklerItem(Properties properties) {
        super(properties.stacksTo(16));
    }

    @Override
    public InteractionResult use(Level level, Player player, InteractionHand hand) {
        ItemStack stack = player.getItemInHand(hand);
        if (level instanceof ServerLevel serverLevel) {
            Vec3 origin = player.position().add(0.0, player.getEyeHeight() * 0.72, 0.0);
            Vec3 look = player.getLookAngle();
            double x = origin.x + look.x * 0.35;
            double y = origin.y + look.y * 0.35;
            double z = origin.z + look.z * 0.35;

            for (int i = 0; i < 14; i++) {
                double vx = (level.getRandom().nextDouble() - 0.5) * 0.16;
                double vy = level.getRandom().nextDouble() * 0.19;
                double vz = (level.getRandom().nextDouble() - 0.5) * 0.16;
                serverLevel.sendParticles(ParticleTypes.FIREWORK, x, y, z, 1, vx, vy, vz, 0.02);
            }
            level.playSound(null, player.blockPosition(), SoundEvents.FIRECHARGE_USE,
                    SoundSource.PLAYERS, 0.5F, 1.6F);
            if (!player.getAbilities().instabuild) stack.shrink(1);
        }
        return InteractionResult.SUCCESS;
    }
}
