package com.newyear.effect;

import net.minecraft.server.level.ServerLevel;
import net.minecraft.world.effect.MobEffect;
import net.minecraft.world.effect.MobEffectCategory;
import net.minecraft.world.entity.LivingEntity;

/** A temporary warmth state that slowly reduces freezing buildup. */
public final class WarmthEffect extends MobEffect {
    public WarmthEffect() {
        super(MobEffectCategory.BENEFICIAL, 0xE8A94A);
    }

    @Override
    public boolean shouldApplyEffectTickThisTick(int duration, int amplifier) {
        return duration % 10 == 0;
    }

    @Override
    public boolean applyEffectTick(ServerLevel level, LivingEntity entity, int amplifier) {
        int reduction = 2 + amplifier;
        entity.setTicksFrozen(Math.max(0, entity.getTicksFrozen() - reduction));
        return true;
    }
}
