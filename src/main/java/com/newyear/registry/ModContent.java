package com.newyear.registry;

import java.util.LinkedHashMap;
import java.util.Map;

import com.newyear.NewYearMod;
import net.fabricmc.fabric.api.creativetab.v1.CreativeModeTabEvents;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.world.item.BlockItem;
import net.minecraft.world.item.CreativeModeTabs;
import net.minecraft.world.item.Item;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.SoundType;
import net.minecraft.world.level.block.state.BlockBehaviour;

public final class ModContent {
    private static final Map<String, Block> BLOCKS = new LinkedHashMap<>();
    private static final Map<String, Item> ITEMS = new LinkedHashMap<>();

    private ModContent() {}

    public static void initialize() {
        registerBlock("garland", 0.25F);
        registerBlock("gift_box", 0.7F);
        registerBlock("gift_stocking", 0.4F);
        registerBlock("ice_lantern", 0.5F);
        registerBlock("window_frost", 0.15F);
        registerBlock("icicle", 0.2F);
        registerBlock("festive_wreath", 0.4F);
        registerBlock("candy_cane_block", 0.6F);
        registerBlock("candy_cane_lamp", 1.0F);
        registerBlock("forest_spruce", 1.0F);
        registerBlock("snowy_grass", 0.2F);
        registerBlock("snowman", 0.3F);
        registerBlock("snow_globe", 0.5F);

        registerItem("candy_cane", 16);
        registerItem("hot_cocoa", 16);
        registerItem("gingerbread_cookie", 16);
        registerItem("santa_hat", 1);
        registerItem("festive_ornaments", 16);
        registerItem("tree_star", 16);
        registerItem("sparkler", 1);
        registerItem("party_popper", 16);
        registerItem("sled", 1);
        registerItem("reindeer_spawn_egg", 64);
        registerItem("music_disc_shchedryk", 1);

        CreativeModeTabEvents.modifyOutputEvent(CreativeModeTabs.BUILDING_BLOCKS).register(output ->
                BLOCKS.values().forEach(block -> output.accept(new ItemStack(block.asItem()))));

        CreativeModeTabEvents.modifyOutputEvent(CreativeModeTabs.INGREDIENTS).register(output ->
                ITEMS.forEach((name, item) -> {
                    if (!BLOCKS.containsKey(name)) {
                        output.accept(new ItemStack(item));
                    }
                }));
    }

    private static Block registerBlock(String path, float strength) {
        Identifier id = Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path);
        ResourceKey<Block> blockKey = ResourceKey.create(Registries.BLOCK, id);
        Block block = new Block(BlockBehaviour.Properties.of()
                .strength(strength)
                .sound(SoundType.WOOD)
                .setId(blockKey));
        Registry.register(BuiltInRegistries.BLOCK, blockKey, block);

        ResourceKey<Item> itemKey = ResourceKey.create(Registries.ITEM, id);
        BlockItem blockItem = new BlockItem(block,
                new Item.Properties().useBlockDescriptionPrefix().setId(itemKey));
        Registry.register(BuiltInRegistries.ITEM, itemKey, blockItem);

        BLOCKS.put(path, block);
        ITEMS.put(path, blockItem);
        return block;
    }

    private static Item registerItem(String path, int maxCount) {
        Identifier id = Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path);
        ResourceKey<Item> itemKey = ResourceKey.create(Registries.ITEM, id);
        Item item = new Item(new Item.Properties().stacksTo(maxCount).setId(itemKey));
        Registry.register(BuiltInRegistries.ITEM, itemKey, item);
        ITEMS.put(path, item);
        return item;
    }
}
