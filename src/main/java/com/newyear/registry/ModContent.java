package com.newyear.registry;

import java.util.LinkedHashMap;
import java.util.Map;
import java.util.function.Function;

import com.newyear.NewYearMod;
import com.newyear.block.CandyCaneLampBlock;
import com.newyear.block.FestiveWreathBlock;
import com.newyear.block.GiftBoxBlock;
import com.newyear.block.GarlandBlock;
import com.newyear.block.IcicleBlock;
import com.newyear.block.IceLanternBlock;
import com.newyear.block.ForestSpruceBlock;
import com.newyear.block.SnowmanBlock;
import com.newyear.block.SnowGlobeBlock;
import com.newyear.block.SnowyGrassBlock;
import com.newyear.block.StockingBlock;
import com.newyear.block.WindowFrostBlock;
import com.newyear.item.HotCocoaItem;
import com.newyear.item.PartyPopperItem;
import com.newyear.item.ReindeerSummonItem;
import com.newyear.item.SparklerItem;
import com.newyear.item.SledItem;
import net.fabricmc.fabric.api.creativetab.v1.CreativeModeTabEvents;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.core.registries.Registries;
import net.minecraft.resources.Identifier;
import net.minecraft.resources.ResourceKey;
import net.minecraft.world.food.FoodProperties;
import net.minecraft.world.item.BlockItem;
import net.minecraft.world.entity.EquipmentSlot;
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
        registerBlock("garland", 0.25F, GarlandBlock::new, BlockBehaviour.Properties.of().noOcclusion().sound(SoundType.WOOL));
        registerBlock("gift_box", 0.7F, GiftBoxBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("gift_stocking", 0.4F, StockingBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("ice_lantern", 0.5F, properties -> new IceLanternBlock(properties.lightLevel(state -> state.getValue(IceLanternBlock.LIT) ? 12 : 0)), BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("window_frost", 0.1F, WindowFrostBlock::new, BlockBehaviour.Properties.of().noOcclusion().noCollision());
        registerBlock("icicle", 0.15F, IcicleBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("festive_wreath", 0.4F, FestiveWreathBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("candy_cane_block", 0.6F);
        registerBlock("candy_cane_lamp", 1.0F,
                properties -> new CandyCaneLampBlock(properties.lightLevel(state ->
                        state.getValue(CandyCaneLampBlock.LIT) ? 15 : 0)),
                BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("forest_spruce", 1.0F, ForestSpruceBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("snowy_grass", 0.1F, SnowyGrassBlock::new, BlockBehaviour.Properties.of().noOcclusion().noCollision());
        registerBlock("snowman", 0.3F, SnowmanBlock::new, BlockBehaviour.Properties.of().noOcclusion());
        registerBlock("snow_globe", 0.5F, SnowGlobeBlock::new, BlockBehaviour.Properties.of().noOcclusion());

        registerFoodItem("candy_cane", 16, 2, 0.25F);
        registerItem("hot_cocoa", 16, HotCocoaItem::new);
        registerFoodItem("gingerbread_cookie", 16, 5, 0.6F);
        registerItem("santa_hat", 1, properties -> new Item(properties.equippable(EquipmentSlot.HEAD)));
        registerItem("festive_ornaments", 16);
        registerItem("tree_star", 16);
        registerItem("sparkler", 16, SparklerItem::new);
        registerItem("party_popper", 16, PartyPopperItem::new);
        registerItem("sled", 1, SledItem::new);
        registerItem("reindeer_spawn_egg", 16, ReindeerSummonItem::new);
        registerItem("music_disc_shchedryk", 1);

        CreativeModeTabEvents.modifyOutputEvent(CreativeModeTabs.BUILDING_BLOCKS).register(output ->
                BLOCKS.values().forEach(block -> output.accept(new ItemStack(block.asItem()))));

        CreativeModeTabEvents.modifyOutputEvent(CreativeModeTabs.FOOD_AND_DRINKS).register(output -> {
            output.accept(new ItemStack(ITEMS.get("candy_cane")));
            output.accept(new ItemStack(ITEMS.get("hot_cocoa")));
            output.accept(new ItemStack(ITEMS.get("gingerbread_cookie")));
        });

        CreativeModeTabEvents.modifyOutputEvent(CreativeModeTabs.INGREDIENTS).register(output ->
                ITEMS.forEach((name, item) -> {
                    if (!BLOCKS.containsKey(name)
                            && !name.equals("candy_cane")
                            && !name.equals("hot_cocoa")
                            && !name.equals("gingerbread_cookie")) {
                        output.accept(new ItemStack(item));
                    }
                }));
    }

    public static Block block(String path) { return BLOCKS.get(path); }
    public static Item item(String path) { return ITEMS.get(path); }

    private static Block registerBlock(String path, float strength) {
        return registerBlock(path, strength, Block::new, BlockBehaviour.Properties.of());
    }

    private static Block registerBlock(String path, float strength, Function<BlockBehaviour.Properties, Block> factory,
                                       BlockBehaviour.Properties baseProperties) {
        Identifier id = Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path);
        ResourceKey<Block> blockKey = ResourceKey.create(Registries.BLOCK, id);
        BlockBehaviour.Properties properties = baseProperties
                .strength(strength)
                .sound(SoundType.WOOD)
                .setId(blockKey);
        Block block = factory.apply(properties);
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
        return registerItem(path, maxCount, Item::new);
    }

    private static Item registerItem(String path, int maxCount, Function<Item.Properties, Item> factory) {
        Identifier id = Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path);
        ResourceKey<Item> itemKey = ResourceKey.create(Registries.ITEM, id);
        Item.Properties properties = new Item.Properties().stacksTo(maxCount).setId(itemKey);
        Item item = factory.apply(properties);
        Registry.register(BuiltInRegistries.ITEM, itemKey, item);
        ITEMS.put(path, item);
        return item;
    }

    private static Item registerFoodItem(String path, int maxCount, int nutrition, float saturation) {
        FoodProperties food = new FoodProperties.Builder()
                .nutrition(nutrition)
                .saturationModifier(saturation)
                .build();
        return registerItem(path, maxCount, properties -> new Item(properties.food(food)));
    }
}
