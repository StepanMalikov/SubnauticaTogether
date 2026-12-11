package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.phys.BlockHitResult;

/** A tabletop snow globe that releases a short, local swirl of snow when used. */
public final class SnowGlobeBlock extends Block {
    public SnowGlobeBlock(Properties properties) {
        super(properties);
    }

    @Override
    protected InteractionResult useWithoutItem(net.minecraft.world.level.block.state.BlockState state,
                                                Level level, BlockPos pos, Player player, BlockHitResult hit) {
        if (!level.isClientSide() && level instanceof ServerLevel serverLevel) {
            double x = pos.getX() + 0.5;
            double y = pos.getY() + 0.65;
            double z = pos.getZ() + 0.5;
            serverLevel.sendParticles(ParticleTypes.SNOWFLAKE, x, y, z,
                    36, 0.32, 0.28, 0.32, 0.035);
            serverLevel.sendParticles(ParticleTypes.CLOUD, x, y, z,
                    8, 0.18, 0.12, 0.18, 0.01);
            level.playSound(null, pos, SoundEvents.AMETHYST_BLOCK_CHIME,
                    SoundSource.BLOCKS, 0.75F, 1.45F);
        }
        return InteractionResult.SUCCESS;
    }
}
