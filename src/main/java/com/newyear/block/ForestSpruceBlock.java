package com.newyear.block;

import com.newyear.registry.ModContent;
import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.util.StringRepresentable;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.context.BlockPlaceContext;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.level.block.state.properties.EnumProperty;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.phys.BlockHitResult;

/** A three-block festive spruce that stores up to three ornament strings and a tree star. */
public final class ForestSpruceBlock extends Block {
    public enum Part implements StringRepresentable {
        BASE("base"),
        MIDDLE("middle"),
        TOP("top");

        private final String name;
        Part(String name) { this.name = name; }
        @Override public String getSerializedName() { return name; }
    }

    public static final EnumProperty<Part> PART = EnumProperty.create("part", Part.class);
    public static final IntegerProperty ORNAMENTS = IntegerProperty.create("ornaments", 0, 3);
    public static final BooleanProperty STAR = BooleanProperty.create("star");

    public ForestSpruceBlock(Properties properties) {
        super(properties.noOcclusion().strength(1.0F).sound(SoundType.WOOD));
        registerDefaultState(defaultBlockState()
                .setValue(PART, Part.BASE)
                .setValue(ORNAMENTS, 0)
                .setValue(STAR, false));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(PART, ORNAMENTS, STAR);
    }

    @Override
    public BlockState getStateForPlacement(BlockPlaceContext context) {
        BlockPos pos = context.getClickedPos();
        Level level = context.getLevel();
        if (!level.getBlockState(pos.below()).isSolidRender()
                || !level.isEmptyBlock(pos.above())
                || !level.isEmptyBlock(pos.above(2))) {
            return null;
        }
        return defaultBlockState().setValue(PART, Part.BASE);
    }

    @Override
    public void setPlacedBy(Level level, BlockPos pos, BlockState state,
                            LivingEntity placer, ItemStack stack) {
        super.setPlacedBy(level, pos, state, placer, stack);
        if (level.isClientSide()) return;
        level.setBlock(pos.above(), state.setValue(PART, Part.MIDDLE), 3);
        level.setBlock(pos.above(2), state.setValue(PART, Part.TOP), 3);
    }

    @Override
    public BlockState playerWillDestroy(Level level, BlockPos pos, BlockState state, Player player) {
        if (!level.isClientSide()) {
            BlockPos base = basePos(pos, state);
            for (int offset = 0; offset < 3; offset++) {
                BlockPos partPos = base.above(offset);
                if (!partPos.equals(pos) && level.getBlockState(partPos).is(this)) {
                    level.setBlock(partPos, Blocks.AIR.defaultBlockState(), 35);
                }
            }
        }
        return super.playerWillDestroy(level, pos, state, player);
    }

    @Override
    protected InteractionResult useItemOn(ItemStack stack, BlockState state, Level level, BlockPos pos,
                                          Player player, InteractionHand hand, BlockHitResult hit) {
        if (level.isClientSide()) return InteractionResult.SUCCESS;
        BlockPos base = basePos(pos, state);
        BlockState baseState = level.getBlockState(base);
        if (!baseState.is(this)) return InteractionResult.PASS;

        if (stack.is(ModContent.item("festive_ornaments"))) {
            int count = baseState.getValue(ORNAMENTS);
            if (count >= 3) return InteractionResult.CONSUME;
            updateDecor(level, base, baseState.setValue(ORNAMENTS, count + 1));
            consume(player, stack);
            playSparkle(level, base.above(1));
            return InteractionResult.SUCCESS;
        }

        if (stack.is(ModContent.item("tree_star"))) {
            if (baseState.getValue(STAR)) return InteractionResult.CONSUME;
            updateDecor(level, base, baseState.setValue(STAR, true));
            consume(player, stack);
            playSparkle(level, base.above(2));
            level.playSound(null, base.above(2), SoundEvents.AMETHYST_BLOCK_CHIME,
                    SoundSource.BLOCKS, 0.8F, 1.5F);
            return InteractionResult.SUCCESS;
        }

        return InteractionResult.PASS;
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (!level.isClientSide()) {
            BlockPos base = basePos(pos, state);
            playSparkle(level, base.above(2));
            level.playSound(null, base, SoundEvents.AMETHYST_BLOCK_CHIME,
                    SoundSource.BLOCKS, 0.5F, 1.2F);
        }
        return InteractionResult.SUCCESS;
    }

    private static BlockPos basePos(BlockPos pos, BlockState state) {
        return switch (state.getValue(PART)) {
            case BASE -> pos;
            case MIDDLE -> pos.below();
            case TOP -> pos.below(2);
        };
    }

    private void updateDecor(Level level, BlockPos base, BlockState newBaseState) {
        for (int offset = 0; offset < 3; offset++) {
            BlockPos partPos = base.above(offset);
            if (level.getBlockState(partPos).is(this)) {
                level.setBlock(partPos, newBaseState.setValue(PART, Part.values()[offset]), 3);
            }
        }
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
