package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.util.StringRepresentable;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.context.BlockPlaceContext;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.LevelReader;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.level.block.state.properties.EnumProperty;
import net.minecraft.world.phys.BlockHitResult;
import net.minecraft.world.phys.shapes.CollisionContext;
import net.minecraft.world.phys.shapes.VoxelShape;

/** Ceiling and wall garland with warm, colorful and blinking display modes. */
public final class GarlandBlock extends Block {
    public enum AttachType implements StringRepresentable {
        CEILING("ceiling"),
        WALL("wall");

        private final String name;
        AttachType(String name) { this.name = name; }
        @Override public String getSerializedName() { return name; }
    }

    public enum GarlandMode implements StringRepresentable {
        WARM("warm"),
        COLORFUL("colorful"),
        BLINKING("blinking");

        private final String name;
        GarlandMode(String name) { this.name = name; }
        @Override public String getSerializedName() { return name; }

        public GarlandMode next() {
            return switch (this) {
                case WARM -> COLORFUL;
                case COLORFUL -> BLINKING;
                case BLINKING -> WARM;
            };
        }
    }

    public static final EnumProperty<AttachType> ATTACH = EnumProperty.create("attach", AttachType.class);
    public static final EnumProperty<Direction> FACING = EnumProperty.create(
            "facing", Direction.class, Direction.NORTH, Direction.SOUTH, Direction.EAST, Direction.WEST);
    public static final EnumProperty<GarlandMode> MODE = EnumProperty.create("mode", GarlandMode.class);
    public static final BooleanProperty POWERED = BooleanProperty.create("powered");
    public static final BooleanProperty WATERLOGGED = BooleanProperty.create("waterlogged");

    private static final VoxelShape CEILING_SHAPE = Block.box(0, 13, 0, 16, 16, 16);
    private static final VoxelShape WALL_NORTH = Block.box(0, 0, 13, 16, 16, 16);
    private static final VoxelShape WALL_SOUTH = Block.box(0, 0, 0, 16, 16, 3);
    private static final VoxelShape WALL_WEST = Block.box(13, 0, 0, 16, 16, 16);
    private static final VoxelShape WALL_EAST = Block.box(0, 0, 0, 3, 16, 16);

    public GarlandBlock(Properties properties) {
        super(properties.noOcclusion().noCollision().strength(0.25F).sound(SoundType.WOOL));
        registerDefaultState(defaultBlockState()
                .setValue(ATTACH, AttachType.CEILING)
                .setValue(FACING, Direction.NORTH)
                .setValue(MODE, GarlandMode.WARM)
                .setValue(POWERED, false)
                .setValue(WATERLOGGED, false));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(ATTACH, FACING, MODE, POWERED, WATERLOGGED);
    }

    @Override
    protected BlockState getStateForPlacement(BlockPlaceContext context) {
        Direction face = context.getClickedFace();
        BlockState state = defaultBlockState()
                .setValue(POWERED, context.getLevel().hasNeighborSignal(context.getClickedPos()));
        if (face == Direction.DOWN) {
            return state.setValue(ATTACH, AttachType.CEILING)
                    .setValue(FACING, context.getHorizontalDirection());
        }
        if (face.getAxis().isHorizontal()) {
            return state.setValue(ATTACH, AttachType.WALL)
                    .setValue(FACING, face.getOpposite());
        }
        return state.setValue(ATTACH, AttachType.CEILING)
                .setValue(FACING, context.getHorizontalDirection());
    }

    @Override
    protected boolean canSurvive(BlockState state, LevelReader level, BlockPos pos) {
        BlockPos support = state.getValue(ATTACH) == AttachType.CEILING
                ? pos.above()
                : pos.relative(state.getValue(FACING).getOpposite());
        return level.getBlockState(support).isSolidRender();
    }

    @Override
    protected VoxelShape getShape(BlockState state, BlockGetter level, BlockPos pos, CollisionContext context) {
        if (state.getValue(ATTACH) == AttachType.CEILING) return CEILING_SHAPE;
        return switch (state.getValue(FACING)) {
            case NORTH -> WALL_NORTH;
            case SOUTH -> WALL_SOUTH;
            case WEST -> WALL_WEST;
            case EAST -> WALL_EAST;
            default -> CEILING_SHAPE;
        };
    }

    @Override
    protected void neighborChanged(BlockState state, Level level, BlockPos pos,
                                   Block sourceBlock, net.minecraft.world.level.redstone.Orientation orientation,
                                   boolean movedByPiston) {
        if (level.isClientSide()) return;
        boolean powered = level.hasNeighborSignal(pos);
        if (powered != state.getValue(POWERED)) {
            BlockState updated = state.setValue(POWERED, powered);
            if (powered) updated = updated.setValue(MODE, GarlandMode.BLINKING);
            level.setBlock(pos, updated, 3);
        }
        if (!state.canSurvive(level, pos)) {
            level.destroyBlock(pos, true);
        }
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (!level.isClientSide() && !state.getValue(POWERED)) {
            level.setBlock(pos, state.setValue(MODE, state.getValue(MODE).next()), 3);
        }
        return InteractionResult.SUCCESS;
    }
}
