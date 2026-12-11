package com.newyear.block;

import com.newyear.config.NewYearConfig;
import com.newyear.registry.ModContent;
import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.entity.Entity;
import net.minecraft.world.entity.InsideBlockEffectApplier;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.EnumProperty;
import net.minecraft.world.phys.shapes.CollisionContext;
import net.minecraft.world.phys.shapes.VoxelShape;

/** A multi-part hanging icicle column with a narrow tip and a wider attachment base. */
public final class IcicleBlock extends Block {
    public enum Thickness implements net.minecraft.util.StringRepresentable {
        TIP("tip"),
        FRUSTUM("frustum"),
        MIDDLE("middle"),
        BASE("base");

        private final String name;

        Thickness(String name) {
            this.name = name;
        }

        @Override
        public String getSerializedName() {
            return name;
        }
    }

    public static final EnumProperty<Thickness> THICKNESS =
            EnumProperty.create("thickness", Thickness.class);

    private static final VoxelShape TIP_SHAPE = Block.box(6.0, 0.0, 6.0, 10.0, 10.0, 10.0);
    private static final VoxelShape FRUSTUM_SHAPE = Block.box(4.0, 0.0, 4.0, 12.0, 16.0, 12.0);
    private static final VoxelShape MIDDLE_SHAPE = Block.box(3.0, 0.0, 3.0, 13.0, 16.0, 13.0);
    private static final VoxelShape BASE_SHAPE = Block.box(2.0, 0.0, 2.0, 14.0, 16.0, 14.0);

    public IcicleBlock(Properties properties) {
        super(properties.noOcclusion().strength(0.15F).sound(SoundType.GLASS));
        registerDefaultState(defaultBlockState().setValue(THICKNESS, Thickness.BASE));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(THICKNESS);
    }

    @Override
    protected VoxelShape getShape(BlockState state, BlockGetter level, BlockPos pos, CollisionContext context) {
        return switch (state.getValue(THICKNESS)) {
            case TIP -> TIP_SHAPE;
            case FRUSTUM -> FRUSTUM_SHAPE;
            case MIDDLE -> MIDDLE_SHAPE;
            case BASE -> BASE_SHAPE;
        };
    }

    @Override
    protected void neighborChanged(BlockState state, Level level, BlockPos pos,
                                   Block sourceBlock, net.minecraft.world.level.redstone.Orientation orientation,
                                   boolean movedByPiston) {
        if (level.isClientSide()) return;
        if (!level.getBlockState(pos.above()).isSolidRender()) {
            dropColumn((ServerLevel) level, pos);
        }
    }

    @Override
    protected void entityInside(BlockState state, Level level, BlockPos pos, Entity entity,
                                InsideBlockEffectApplier effectApplier, boolean isPrecise) {
        if (level.isClientSide() || !(level instanceof ServerLevel serverLevel)) return;
        if (!NewYearConfig.COMMON.iciclesFallOnStepAbove || entity.getDeltaMovement().y >= -0.12) return;
        dropColumn(serverLevel, pos);
    }

    public static void dropColumn(ServerLevel level, BlockPos hitPos) {
        var block = ModContent.block("icicle");
        if (block == null || !level.getBlockState(hitPos).is(block)) return;

        BlockPos top = hitPos;
        for (int i = 0; i < 12 && level.getBlockState(top.above()).is(block); i++) {
            top = top.above();
        }

        BlockPos cursor = top;
        int removed = 0;
        while (removed < 12 && level.getBlockState(cursor).is(block)) {
            level.destroyBlock(cursor, false);
            level.sendParticles(ParticleTypes.SNOWFLAKE,
                    cursor.getX() + 0.5, cursor.getY() + 0.5, cursor.getZ() + 0.5,
                    4, 0.14, 0.18, 0.14, 0.025);
            cursor = cursor.below();
            removed++;
        }

        if (removed > 0) {
            var item = ModContent.item("icicle");
            if (item != null) Block.popResource(level, hitPos, new ItemStack(item));
            level.playSound(null, hitPos, SoundEvents.GLASS_BREAK, SoundSource.BLOCKS, 0.8F, 0.75F);
        }
    }
}
