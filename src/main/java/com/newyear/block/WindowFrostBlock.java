package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BlockStateProperties;
import net.minecraft.world.level.block.state.properties.DirectionProperty;
import net.minecraft.world.phys.shapes.CollisionContext;
import net.minecraft.world.phys.shapes.VoxelShape;

/** A thin, non-colliding frost film attached to the face of glass or a window pane. */
public final class WindowFrostBlock extends Block {
    public static final DirectionProperty FACING = BlockStateProperties.FACING;

    private static final VoxelShape NORTH = Block.box(0, 0, 0, 16, 16, 1);
    private static final VoxelShape SOUTH = Block.box(0, 0, 15, 16, 16, 16);
    private static final VoxelShape WEST = Block.box(0, 0, 0, 1, 16, 16);
    private static final VoxelShape EAST = Block.box(15, 0, 0, 16, 16, 16);
    private static final VoxelShape DOWN = Block.box(0, 0, 0, 16, 1, 16);
    private static final VoxelShape UP = Block.box(0, 15, 0, 16, 16, 16);

    public WindowFrostBlock(Properties properties) {
        super(properties.noOcclusion().noCollission().strength(0.1F).sound(SoundType.GLASS));
        registerDefaultState(defaultBlockState().setValue(FACING, Direction.NORTH));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(FACING);
    }

    @Override
    protected VoxelShape getShape(BlockState state, BlockGetter level, BlockPos pos, CollisionContext context) {
        return switch (state.getValue(FACING)) {
            case NORTH -> NORTH;
            case SOUTH -> SOUTH;
            case WEST -> WEST;
            case EAST -> EAST;
            case DOWN -> DOWN;
            case UP -> UP;
        };
    }
}
