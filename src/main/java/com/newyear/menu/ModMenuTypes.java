package com.newyear.menu;

import com.newyear.NewYearMod;
import net.minecraft.core.Registry;
import net.minecraft.core.registries.BuiltInRegistries;
import net.minecraft.resources.Identifier;
import net.minecraft.world.flag.FeatureFlagSet;
import net.minecraft.world.inventory.AbstractContainerMenu;
import net.minecraft.world.inventory.MenuType;

public final class ModMenuTypes {
    public static final MenuType<GiftBoxMenu> GIFT_BOX = register("gift_box", GiftBoxMenu::new);

    private ModMenuTypes() {}

    private static <T extends AbstractContainerMenu> MenuType<T> register(
            String path, MenuType.MenuSupplier<T> factory) {
        return Registry.register(
                BuiltInRegistries.MENU,
                Identifier.fromNamespaceAndPath(NewYearMod.MOD_ID, path),
                new MenuType<>(factory, FeatureFlagSet.of())
        );
    }

    public static void initialize() {
        // Force class initialization so menu types are registered.
    }
}
