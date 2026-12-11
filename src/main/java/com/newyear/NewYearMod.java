package com.newyear;

import com.newyear.command.NewYearCommands;
import com.newyear.block.entity.ModBlockEntities;
import com.newyear.menu.ModMenuTypes;
import com.newyear.config.NewYearConfig;
import com.newyear.event.WinterServerEvents;
import com.newyear.event.SledHarnessEvents;
import com.newyear.registry.ModContent;
import com.newyear.registry.ModEntityTypes;
import net.fabricmc.api.ModInitializer;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

public final class NewYearMod implements ModInitializer {
    public static final String MOD_ID = "newyear";
    public static final Logger LOGGER = LoggerFactory.getLogger("Frost & Hearth");

    @Override
    public void onInitialize() {
        NewYearConfig.load();
        ModEntityTypes.initialize();
        ModContent.initialize();
        ModBlockEntities.initialize();
        ModMenuTypes.initialize();
        WinterServerEvents.register();
        SledHarnessEvents.register();
        NewYearCommands.register();
        LOGGER.info("Frost & Hearth for Minecraft 26.3 initialized.");
    }
}
