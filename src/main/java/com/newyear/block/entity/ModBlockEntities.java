package com.newyear.block.entity;

import com.newyear.NewYearMod;
import com.newyear.registry.ModContent;
import net.fabricmc.fabric.api.object.builder.v1.block.entity.FabricBlockEntityTypeBuilder;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.resources.Identifier;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.entity.BlockEntity;
import net.minecraft.world.level.block.entity.BlockEntityType;

public final class ModBlockEntities {
    public static final BlockEntityType<GiftBoxBlockEntity> GIFT_BOX = register(
            "gift_box", GiftBoxBlockEntity::new, ModContent.block("gift_box"));

    public static final BlockEntityType<StockingBlockEntity> STOCKING = register(
            "stocking", StockingBlockEntity::new, ModContent.block("gift_stocking"));

    private ModBlockEntities() {}

    private static <T extends BlockEntity> BlockEntityType<T> register(
            String path, FabricBlockEntityTypeBuilder.Factory<? extends T> factory, Block... blocks) {
        Identifier id = Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path);
        return Registry.register(
                BuiltInRegistries.BLOCK_ENTITY_TYPE,
                id,
                FabricBlockEntityTypeBuilder.<T>create(factory, blocks).build()
        );
    }

    public static void initialize() {
        // Force class initialization after the referenced blocks have been registered.
    }
}
