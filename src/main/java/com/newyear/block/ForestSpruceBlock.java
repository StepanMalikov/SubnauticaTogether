package com.newyear.block;

import com.newyear.registry.ModContent;
import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.phys.BlockHitResult;

/** A small festive spruce decoration that accepts ornaments and a tree star. */
public final class ForestSpruceBlock extends Block {
    public static final IntegerProperty ORNAMENTS = IntegerProperty.create("ornaments", 0, 3);
    public static final BooleanProperty STAR = BooleanProperty.create("star");

    public ForestSpruceBlock(Properties properties) {
        super(properties.noOcclusion().strength(1.0F).sound(SoundType.WOOD));
        registerDefaultState(defaultBlockState().setValue(ORNAMENTS, 0).setValue(STAR, false));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(ORNAMENTS, STAR);
    }

    @Override
    protected InteractionResult useItemOn(ItemStack stack, BlockState state, Level level, BlockPos pos,
                                          Player player, InteractionHand hand, BlockHitResult hit) {
        if (level.isClientSide()) return InteractionResult.SUCCESS;

        if (stack.is(ModContent.item("festive_ornaments"))) {
            int count = state.getValue(ORNAMENTS);
            if (count >= 3) return InteractionResult.CONSUME;
            level.setBlock(pos, state.setValue(ORNAMENTS, count + 1), 3);
            consume(player, stack);
            playSparkle(level, pos);
            return InteractionResult.SUCCESS;
        }

        if (stack.is(ModContent.item("tree_star"))) {
            if (state.getValue(STAR)) return InteractionResult.CONSUME;
            level.setBlock(pos, state.setValue(STAR, true), 3);
            consume(player, stack);
            playSparkle(level, pos.above());
            level.playSound(null, pos, SoundEvents.AMETHYST_BLOCK_CHIME,
                    SoundSource.BLOCKS, 0.8F, 1.5F);
            return InteractionResult.SUCCESS;
        }

        return InteractionResult.PASS;
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (!level.isClientSide()) {
            playSparkle(level, pos);
            level.playSound(null, pos, SoundEvents.AMETHYST_BLOCK_CHIME,
                    SoundSource.BLOCKS, 0.5F, 1.2F);
        }
        return InteractionResult.SUCCESS;
    }

    private static void consume(Player player, ItemStack stack) {
        if (!player.getAbilities().instabuild) stack.shrink(1);
    }

    private static void playSparkle(Level level, BlockPos pos) {
        if (level instanceof net.minecraft.server.level.ServerLevel serverLevel) {
            serverLevel.sendParticles(ParticleTypes.END_ROD,
                    pos.getX() + 0.5, pos.getY() + 0.75, pos.getZ() + 0.5,
                    8, 0.22, 0.28, 0.22, 0.015);
        }
    }
}
