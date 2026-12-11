package com.newyear.item;

import com.newyear.registry.ModEntityTypes;
import net.minecraft.core.BlockPos;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.stats.Stats;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Blocks;

/** Places a rideable two-seat sled on snow or ice and seats the user immediately. */
public final class SledItem extends Item {
    public SledItem(Properties properties) {
        super(properties.stacksTo(1));
    }

    @Override
    public InteractionResult use(Level level, Player player, InteractionHand hand) {
        ItemStack stack = player.getItemInHand(hand);
        if (level.isClientSide()) return InteractionResult.SUCCESS;
        if (!(level instanceof ServerLevel serverLevel)) return InteractionResult.PASS;

        BlockPos spawnPos = player.blockPosition().relative(player.getDirection().getOpposite());
        BlockPos floorPos = spawnPos.below();
        var floor = serverLevel.getBlockState(floorPos);
        boolean suitableSurface = floor.is(Blocks.SNOW)
                || floor.is(Blocks.SNOW_BLOCK)
                || floor.is(Blocks.POWDER_SNOW)
                || floor.is(Blocks.ICE)
                || floor.is(Blocks.PACKED_ICE)
                || floor.is(Blocks.BLUE_ICE);
        if (!suitableSurface || !serverLevel.isEmptyBlock(spawnPos)) {
            return InteractionResult.FAIL;
        }

        var sled = ModEntityTypes.SLED.spawn(
                serverLevel, null, spawnPos, EntitySpawnReason.SPAWN_ITEM_USE, true, false
        );
        if (sled == null) return InteractionResult.FAIL;

        sled.setYRot(player.getYRot());
        player.startRiding(sled);
        if (!player.getAbilities().instabuild) stack.shrink(1);
        player.awardStat(Stats.ITEM_USED.get(this));
        return InteractionResult.SUCCESS;
    }
}
