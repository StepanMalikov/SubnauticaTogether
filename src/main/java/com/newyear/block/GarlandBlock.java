package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.phys.BlockHitResult;

/** A placeable light string with three selectable display modes. */
public final class GarlandBlock extends Block {
    public static final IntegerProperty MODE = IntegerProperty.create("mode", 0, 2);

    public GarlandBlock(Properties properties) {
        super(properties);
        registerDefaultState(defaultBlockState().setValue(MODE, 0));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(MODE);
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (!player.isShiftKeyDown() && !level.isClientSide()) {
            int nextMode = (state.getValue(MODE) + 1) % 3;
            level.setBlock(pos, state.setValue(MODE, nextMode), 3);
        }
        return InteractionResult.SUCCESS;
    }
}
