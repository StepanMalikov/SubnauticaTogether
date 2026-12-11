package com.newyear.block;

import com.newyear.block.entity.StockingBlockEntity;
import net.minecraft.core.BlockPos;
import net.minecraft.sounds.SoundEvents;
import net.minecraft.sounds.SoundSource;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.BaseEntityBlock;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.StateDefinition;
import net.minecraft.world.level.block.state.properties.BooleanProperty;
import net.minecraft.world.phys.BlockHitResult;

/** A wall stocking with a saved item slot that refills on a configurable schedule. */
public final class StockingBlock extends BaseEntityBlock {
    public static final BooleanProperty FILLED = BooleanProperty.create("filled");

    public StockingBlock(Properties properties) {
        super(properties.noOcclusion().strength(0.4F));
        registerDefaultState(defaultBlockState().setValue(FILLED, false));
    }

    @Override
    protected void createBlockStateDefinition(StateDefinition.Builder<Block, BlockState> builder) {
        builder.add(FILLED);
    }

    @Override
    public BlockEntity newBlockEntity(BlockPos pos, BlockState state) {
        return new StockingBlockEntity(pos, state);
    }

    @Override
    public BlockState playerWillDestroy(Level level, BlockPos pos, BlockState state, Player player) {
        if (!level.isClientSide() && level.getBlockEntity(pos) instanceof StockingBlockEntity stocking) {
            ItemStack reward = stocking.takeReward();
            if (!reward.isEmpty()) Block.popResource(level, pos, reward);
        }
        return super.playerWillDestroy(level, pos, state, player);
    }

    @Override
    protected InteractionResult useWithoutItem(BlockState state, Level level, BlockPos pos,
                                                Player player, BlockHitResult hit) {
        if (level.isClientSide()) return InteractionResult.SUCCESS;
        if (!(level.getBlockEntity(pos) instanceof StockingBlockEntity stocking)) {
            return InteractionResult.CONSUME;
        }

        ItemStack reward = stocking.takeReward();
        if (reward.isEmpty()) {
            level.setBlock(pos, state.setValue(FILLED, false), 3);
            return InteractionResult.CONSUME;
        }

        if (!player.getInventory().add(reward)) {
            Block.popResource(level, pos, reward);
        }
        level.setBlock(pos, state.setValue(FILLED, false), 3);
        level.playSound(null, pos, SoundEvents.AMETHYST_BLOCK_CHIME,
                SoundSource.BLOCKS, 0.65F, 1.25F);
        return InteractionResult.SUCCESS;
    }

    public static ItemStack chooseReward(Level level) {
        return switch (level.getRandom().nextInt(5)) {
            case 0 -> new ItemStack(Items.COOKIE, 2 + level.getRandom().nextInt(3));
            case 1 -> new ItemStack(Items.SWEET_BERRIES, 3 + level.getRandom().nextInt(4));
            case 2 -> new ItemStack(Items.GLOW_BERRIES, 2 + level.getRandom().nextInt(3));
            case 3 -> new ItemStack(Items.HONEY_BOTTLE);
            default -> new ItemStack(Items.GOLDEN_CARROT);
        };
    }
}
