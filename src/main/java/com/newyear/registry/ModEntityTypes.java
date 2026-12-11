package com.newyear.registry;

import com.newyear.NewYearMod;
import com.newyear.entity.ReindeerEntity;
import com.newyear.entity.SledEntity;
import com.newyear.entity.SantaSleighEntity;
import net.fabricmc.fabric.api.object.builder.v1.entity.FabricDefaultAttributeRegistry;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.world.entity.EntityType;
import net.minecraft.world.entity.MobCategory;
import net.minecraft.world.entity.ai.attributes.AttributeSupplier;
import net.minecraft.world.entity.animal.equine.AbstractHorse;

public final class ModEntityTypes {
    public static final ResourceKey<EntityType<?>> REINDEER_KEY =
            ResourceKey.create(Registries.ENTITY_TYPE,
                    Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, "reindeer"));

    public static final EntityType<ReindeerEntity> REINDEER = Registry.register(
            BuiltInRegistries.ENTITY_TYPE,
            REINDEER_KEY,
            EntityType.Builder.of(ReindeerEntity::new, MobCategory.CREATURE)
                    .sized(1.3965F, 1.6F)
                    .clientTrackingRange(10)
                    .build(REINDEER_KEY)
    );

    public static final ResourceKey<EntityType<?>> SLED_KEY =
            ResourceKey.create(Registries.ENTITY_TYPE,
                    Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, "sled"));

    public static final EntityType<SledEntity> SLED = Registry.register(
            BuiltInRegistries.ENTITY_TYPE,
            SLED_KEY,
            EntityType.Builder.of(SledEntity::new, MobCategory.MISC)
                    .sized(1.375F, 0.5625F)
                    .clientTrackingRange(10)
                    .build(SLED_KEY)
    );

    public static final ResourceKey<EntityType<?>> SANTA_SLEIGH_KEY =
            ResourceKey.create(Registries.ENTITY_TYPE,
                    Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, "santa_sleigh"));

    public static final EntityType<SantaSleighEntity> SANTA_SLEIGH = Registry.register(
            BuiltInRegistries.ENTITY_TYPE,
            SANTA_SLEIGH_KEY,
            EntityType.Builder.of(SantaSleighEntity::new, MobCategory.MISC)
                    .sized(1.6F, 0.9F)
                    .clientTrackingRange(12)
                    .build(SANTA_SLEIGH_KEY)
    );

    private ModEntityTypes() {}

    public static void initialize() {
        FabricDefaultAttributeRegistry.register(REINDEER, AbstractHorse.createBaseHorseAttributes());
        NewYearMod.LOGGER.info("Registered Frost & Hearth reindeer entity type.");
    }
}
