package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.phys.BlockHitResult;

/** Decorative snowman that can wear and remove a carved-pumpkin hat. */
public final class SnowmanBlock extends Block {
    public static final BooleanProperty HAT = BooleanProperty.create("hat");

    public SnowmanBlock(Properties properties) {
        super(properties.noOcclusion().strength(0.3F).sound(SoundType.SNOW));
        registerDefaultState(defaultBlockState().setValue(HAT, false));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(HAT);
    }

    @Override
    protected InteractionResult useItemOn(ItemStack stack, BlockState state, Level level, BlockPos pos,
                                          Player player, InteractionHand hand, BlockHitResult hit) {
        if (!stack.is(Items.CARVED_PUMPKIN)) return InteractionResult.PASS;
        if (state.getValue(HAT)) return InteractionResult.CONSUME;
        if (!level.isClientSide()) {
            level.setBlock(pos, state.setValue(HAT, true), 3);
            if (!player.getAbilities().instabuild) stack.shrink(1);
            level.playSound(null, pos, SoundEvents.SNOW_PLACE, SoundSource.BLOCKS, 0.8F, 1.0F);
            snowParticles(level, pos);
        }
        return InteractionResult.SUCCESS;
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (!player.isShiftKeyDown() || !state.getValue(HAT)) {
            if (!level.isClientSide()) snowParticles(level, pos);
            return InteractionResult.SUCCESS;
        }

        if (!level.isClientSide()) {
            level.setBlock(pos, state.setValue(HAT, false), 3);
            Block.popResource(level, pos.above(), new ItemStack(Items.CARVED_PUMPKIN));
            level.playSound(null, pos, SoundEvents.SNOW_BREAK, SoundSource.BLOCKS, 0.8F, 1.1F);
        }
        return InteractionResult.SUCCESS;
    }

    private static void snowParticles(Level level, BlockPos pos) {
        if (level instanceof ServerLevel serverLevel) {
            serverLevel.sendParticles(ParticleTypes.SNOWFLAKE,
                    pos.getX() + 0.5, pos.getY() + 1.0, pos.getZ() + 0.5,
                    12, 0.22, 0.24, 0.22, 0.015);
        }
    }
}
