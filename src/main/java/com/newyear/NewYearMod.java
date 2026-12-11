package com.newyear;

import com.newyear.registry.ModContent;
import net.fabricmc.api.ModInitializer;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

public final class NewYearMod implements ModInitializer {
    public static final String MOD_ID = "newyear";
    public static final Logger LOGGER = LoggerFactory.getLogger("Frost & Hearth");

    @Override
    public void onInitialize() {
        ModContent.initialize();
        LOGGER.info("Frost & Hearth compatibility port for Minecraft 26.3 initialized.");
    }
}
