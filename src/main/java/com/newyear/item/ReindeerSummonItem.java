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

/** A hand-held token that summons a reindeer beside its user. */
public final class ReindeerSummonItem extends Item {
    public ReindeerSummonItem(Properties properties) {
        super(properties.stacksTo(16));
    }

    @Override
    public InteractionResult use(Level level, Player player, InteractionHand hand) {
        ItemStack stack = player.getItemInHand(hand);
        if (level.isClientSide()) return InteractionResult.SUCCESS;
        if (!(level instanceof ServerLevel serverLevel)) return InteractionResult.PASS;

        BlockPos spawnPos = player.blockPosition().relative(player.getDirection());
        var reindeer = ModEntityTypes.REINDEER.spawn(
                serverLevel, null, spawnPos, EntitySpawnReason.SPAWN_ITEM_USE, true, false
        );
        if (reindeer == null) return InteractionResult.FAIL;

        if (!player.getAbilities().instabuild) stack.shrink(1);
        player.awardStat(Stats.ITEM_USED.get(this));
        return InteractionResult.SUCCESS;
    }
}
