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

/** Fires a cone of confetti-like particles in the direction the player is looking. */
public final class PartyPopperItem extends Item {
    public PartyPopperItem(Properties properties) {
        super(properties.stacksTo(16));
    }

    @Override
    public InteractionResult use(Level level, Player player, InteractionHand hand) {
        ItemStack stack = player.getItemInHand(hand);
        if (level instanceof ServerLevel serverLevel) {
            Vec3 origin = player.position().add(0.0, player.getEyeHeight() * 0.72, 0.0);
            Vec3 look = player.getLookAngle();
            double x = origin.x + look.x * 0.55;
            double y = origin.y + look.y * 0.55;
            double z = origin.z + look.z * 0.55;
            for (int i = 0; i < 36; i++) {
                double vx = look.x * 0.15 + (level.getRandom().nextDouble() - 0.5) * 0.42;
                double vy = look.y * 0.15 + (level.getRandom().nextDouble() - 0.35) * 0.42;
                double vz = look.z * 0.15 + (level.getRandom().nextDouble() - 0.5) * 0.42;
                serverLevel.sendParticles(ParticleTypes.FIREWORK, x, y, z, 1, vx, vy, vz, 0.03);
            }
            level.playSound(null, player.blockPosition(), SoundEvents.FIREWORK_ROCKET_BLAST,
                    SoundSource.PLAYERS, 0.8F, 1.0F);
            if (!player.getAbilities().instabuild) stack.shrink(1);
        }
        return InteractionResult.SUCCESS;
    }
}
