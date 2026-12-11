package com.newyear.event;

import java.util.Comparator;

import com.newyear.entity.ReindeerEntity;
import com.newyear.entity.SledEntity;
import net.fabricmc.fabric.api.event.player.UseEntityCallback;
import net.minecraft.world.InteractionHand;
import net.minecraft.world.InteractionResult;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;

/** Shift-right-click a sled with a lead to harness a nearby reindeer. */
public final class SledHarnessEvents {
    private SledHarnessEvents() {}

    public static void register() {
        UseEntityCallback.EVENT.register((player, level, hand, target, hit) -> {
            if (!(target instanceof SledEntity sled) || player.isSpectator() || !player.isShiftKeyDown()) {
                return InteractionResult.PASS;
            }

            ItemStack held = player.getItemInHand(hand);
            boolean holdingLead = held.is(Items.LEAD);

            if (level.isClientSide()) {
                return holdingLead || sled.hasHarnessedReindeer()
                        ? InteractionResult.SUCCESS
                        : InteractionResult.PASS;
            }

            if (holdingLead && !sled.hasHarnessedReindeer()) {
                ReindeerEntity nearest = level.getEntitiesOfClass(
                                ReindeerEntity.class,
                                sled.getBoundingBox().inflate(12.0),
                                reindeer -> reindeer.isAlive()
                                        && !reindeer.isPassenger()
                                        && !reindeer.isVehicle()
                                        && !reindeer.isTamed()
                        ).stream()
                        .min(Comparator.comparingDouble(sled::distanceToSqr))
                        .orElse(null);

                if (nearest == null || !sled.harnessReindeer(nearest)) {
                    return InteractionResult.FAIL;
                }

                if (!player.getAbilities().instabuild) held.shrink(1);
                return InteractionResult.SUCCESS;
            }

            if (!holdingLead && sled.hasHarnessedReindeer()) {
                ReindeerEntity released = sled.unharnessReindeer();
                if (released != null) {
                    ItemStack lead = new ItemStack(Items.LEAD);
                    if (!player.getInventory().add(lead)) {
                        player.drop(lead, false);
                    }
                }
                return InteractionResult.SUCCESS;
            }

            return InteractionResult.PASS;
        });
    }
}
