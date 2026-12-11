package com.newyear.item;

import com.newyear.registry.ModEffects;
import net.minecraft.world.effect.MobEffectInstance;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.component.Consumable;
import net.minecraft.world.item.component.Consumables;
import net.minecraft.world.item.consume_effects.ApplyStatusEffectsConsumeEffect;

/** Drinkable cocoa that replenishes hunger and temporarily warms the player. */
public final class HotCocoaItem extends Item {
    public HotCocoaItem(Properties properties) {
        super(properties.food(
                new net.minecraft.world.food.FoodProperties.Builder()
                        .nutrition(4)
                        .saturationModifier(0.7F)
                        .alwaysEdible()
                        .build(),
                createConsumable()
        ));
    }

    private static Consumable createConsumable() {
        return Consumables.defaultFood()
                .onConsume(new ApplyStatusEffectsConsumeEffect(
                        new MobEffectInstance(ModEffects.WARMTH, 20 * 90, 0, false, true, true), 1.0F))
                .build();
    }
}
