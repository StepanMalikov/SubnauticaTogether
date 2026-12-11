package com.newyear.weather;

import net.minecraft.core.BlockPos;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.biome.Biome;

/**
 * Shared biome/dimension rules for winter gameplay.
 * Hot desert biomes and non-Overworld dimensions are intentionally excluded.
 */
public final class WinterWorldTracker {
    private WinterWorldTracker() {}

    public static boolean isExcluded(Level level, BlockPos pos) {
        if (level == null || !Level.OVERWORLD.equals(level.dimension())) {
            return true;
        }

        Biome biome = level.getBiome(pos).value();
        // Desert biomes are consistently hot; using temperature avoids depending
        // on optional tags that may not exist in every datapack.
        return biome.getBaseTemperature() >= 1.5F;
    }

    public static boolean shouldForceSnow(Level level, BlockPos pos) {
        return level != null
                && !isExcluded(level, pos)
                && level.dimensionType().hasSkyLight();
    }

    public static boolean isWinterAtmosphereAt(Level level, BlockPos pos) {
        return shouldForceSnow(level, pos);
    }
}
