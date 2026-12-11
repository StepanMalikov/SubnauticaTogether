package com.newyear.event;

import java.util.Map;
import java.util.WeakHashMap;

import com.newyear.config.NewYearConfig;
import com.newyear.weather.WinterWorldTracker;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerTickEvents;
import net.minecraft.core.BlockPos;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.LightLayer;
import net.minecraft.world.level.block.Blocks;
import net.minecraft.world.level.block.SnowLayerBlock;
import net.minecraft.world.level.levelgen.Heightmap;

/**
 * Server-authoritative winter weather cycle and gradual snow accumulation.
 * The client never decides whether a block may be changed.
 */
public final class WinterServerEvents {
    private static final Map<ServerLevel, WeatherCycle> CYCLES = new WeakHashMap<>();
    private static final int DRIFT_INTERVAL_TICKS = 240;
    private static final int DRIFT_ATTEMPTS_PER_PLAYER = 3;

    private WinterServerEvents() {}

    public static void register() {
        ServerTickEvents.END_LEVEL_TICK.register(WinterServerEvents::tickLevel);
    }

    public static boolean isSnowing(ServerLevel level) {
        WeatherCycle cycle = CYCLES.get(level);
        return cycle != null && cycle.snowing;
    }

    public static void forceWeather(ServerLevel level, boolean snowing) {
        WeatherCycle cycle = CYCLES.computeIfAbsent(level, ignored -> new WeatherCycle());
        cycle.snowing = snowing;
        cycle.nextSwitchAt = level.getGameTime() + duration(level, snowing);
        applyVanillaWeather(level, snowing);
    }

    public static void resetWeatherCycle(ServerLevel level) {
        CYCLES.remove(level);
    }

    private static void tickLevel(ServerLevel level) {
        if (!Level.OVERWORLD.equals(level.dimension())) {
            return;
        }

        NewYearConfig.CommonData config = NewYearConfig.COMMON;
        if (!config.eternalSnowEverywhereExceptDesert) {
            return;
        }

        WeatherCycle cycle = CYCLES.computeIfAbsent(level, ignored -> createInitialCycle(level));
        long now = level.getGameTime();

        if (now >= cycle.nextSwitchAt) {
            cycle.snowing = !cycle.snowing;
            cycle.nextSwitchAt = now + duration(level, cycle.snowing);
            applyVanillaWeather(level, cycle.snowing);
        } else if (config.enableForcedOvercast && now % 100L == 0L) {
            // Keep the vanilla weather controller aligned with the mod's cycle.
            applyVanillaWeather(level, cycle.snowing);
        }

        if (config.enableSnowdrifts && cycle.snowing && now % DRIFT_INTERVAL_TICKS == 0L) {
            for (ServerPlayer player : level.players()) {
                accumulateSnowNear(level, player, config.maxSnowdriftLayers);
            }
        }
    }

    private static WeatherCycle createInitialCycle(ServerLevel level) {
        WeatherCycle cycle = new WeatherCycle();
        cycle.snowing = true;
        cycle.nextSwitchAt = level.getGameTime() + duration(level, true);
        applyVanillaWeather(level, true);
        return cycle;
    }

    private static long duration(ServerLevel level, boolean snowing) {
        NewYearConfig.CommonData config = NewYearConfig.COMMON;
        int min = snowing ? config.snowDurationMinTicks : config.clearPauseMinTicks;
        int max = snowing ? config.snowDurationMaxTicks : config.clearPauseMaxTicks;
        if (max <= min) return min;
        return min + level.getRandom().nextInt(max - min + 1);
    }

    private static void applyVanillaWeather(ServerLevel level, boolean snowing) {
        if (!NewYearConfig.COMMON.enableForcedOvercast) {
            return;
        }
        if (snowing) {
            level.setWeatherParameters(0, 24_000, true, false);
        } else {
            level.setWeatherParameters(24_000, 0, false, false);
        }
    }

    private static void accumulateSnowNear(ServerLevel level, ServerPlayer player, int maxLayers) {
        var random = level.getRandom();
        int radius = 5;
        for (int attempt = 0; attempt < DRIFT_ATTEMPTS_PER_PLAYER; attempt++) {
            int x = player.blockPosition().getX() + random.nextInt(radius * 2 + 1) - radius;
            int z = player.blockPosition().getZ() + random.nextInt(radius * 2 + 1) - radius;
            BlockPos column = new BlockPos(x, level.getMaxBuildHeight() - 1, z);
            BlockPos ground = level.getHeightmapPos(Heightmap.Types.MOTION_BLOCKING_NO_LEAVES, column);
            BlockPos snowPos = ground.above();

            if (snowPos.getY() >= level.getMaxBuildHeight()
                    || !WinterWorldTracker.shouldForceSnow(level, snowPos)
                    || level.getBrightness(LightLayer.BLOCK, snowPos) >= 10
                    || isNearHeat(level, snowPos)) {
                continue;
            }

            var current = level.getBlockState(snowPos);
            if (current.isAir() && level.getBlockState(ground).isSolidRender(level, ground)) {
                level.setBlock(snowPos, Blocks.SNOW.defaultBlockState(), 3);
            } else if (current.is(Blocks.SNOW)) {
                int layers = current.getValue(SnowLayerBlock.LAYERS);
                if (layers < maxLayers) {
                    level.setBlock(snowPos, current.setValue(SnowLayerBlock.LAYERS, layers + 1), 3);
                }
            }
        }
    }

    private static boolean isNearHeat(ServerLevel level, BlockPos pos) {
        for (BlockPos check : BlockPos.betweenClosed(pos.offset(-1, -1, -1), pos.offset(1, 1, 1))) {
            var state = level.getBlockState(check);
            if (state.is(Blocks.FIRE)
                    || state.is(Blocks.SOUL_FIRE)
                    || state.is(Blocks.LAVA)
                    || state.is(Blocks.MAGMA_BLOCK)
                    || state.is(Blocks.CAMPFIRE)
                    || state.is(Blocks.SOUL_CAMPFIRE)
                    || state.is(Blocks.TORCH)
                    || state.is(Blocks.WALL_TORCH)
                    || state.is(Blocks.LANTERN)) {
                return true;
            }
        }
        return false;
    }

    private static final class WeatherCycle {
        private boolean snowing;
        private long nextSwitchAt;
    }
}
