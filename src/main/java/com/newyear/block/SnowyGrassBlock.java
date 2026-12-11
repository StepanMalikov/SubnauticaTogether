package com.newyear.block;

import net.minecraft.core.BlockPos;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.IntegerProperty;
import net.minecraft.world.phys.shapes.CollisionContext;
import net.minecraft.world.phys.shapes.VoxelShape;

/** A replaceable snow-covered flora block that retains the shape category of the original plant. */
public final class SnowyGrassBlock extends Block {
    public enum FloraType implements net.minecraft.util.StringRepresentable {
        GRASS("grass"),
        FERN("fern"),
        TALL_GRASS("tall_grass"),
        LARGE_FERN("large_fern");

        private final String name;

        FloraType(String name) {
            this.name = name;
        }

        @Override
        public String getSerializedName() {
            return name;
        }
    }

    public static final net.minecraft.world.level.block.state.properties.EnumProperty<FloraType> FLORA =
            net.minecraft.world.level.block.state.properties.EnumProperty.create("flora", FloraType.class);
    public static final IntegerProperty LAYERS = IntegerProperty.create("layers", 1, 8);

    public SnowyGrassBlock(Properties properties) {
        super(properties.noOcclusion().noCollision().strength(0.1F).sound(SoundType.SNOW));
        registerDefaultState(defaultBlockState().setValue(FLORA, FloraType.GRASS).setValue(LAYERS, 1));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(FLORA, LAYERS);
    }

    @Override
    protected VoxelShape getShape(BlockState state, BlockGetter level, BlockPos pos, CollisionContext context) {
        return Block.box(0.0, 0.0, 0.0, 16.0, state.getValue(LAYERS) * 2.0, 16.0);
    }

    public static FloraType floraFor(BlockState plant) {
        var key = net.minecraft.core.registries.BuiltInRegistries.BLOCK.getKey(plant.getBlock());
        if (key == null || !key.getNamespace().equals("minecraft")) return FloraType.GRASS;
        return switch (key.getPath()) {
            case "fern" -> FloraType.FERN;
            case "tall_grass" -> FloraType.TALL_GRASS;
            case "large_fern" -> FloraType.LARGE_FERN;
            default -> FloraType.GRASS;
        };
    }
}
