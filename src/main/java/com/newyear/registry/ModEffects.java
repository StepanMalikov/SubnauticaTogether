package com.newyear.registry;

import com.newyear.NewYearMod;
import com.newyear.effect.WarmthEffect;
import net.minecraft.core.Holder;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.resources.Identifier;
import net.minecraft.world.effect.MobEffect;

public final class ModEffects {
    public static final Holder<MobEffect> WARMTH = Registry.registerForHolder(
            BuiltInRegistries.MOB_EFFECT,
            Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, "warmth"),
            new WarmthEffect()
    );

    private ModEffects() {}
}
