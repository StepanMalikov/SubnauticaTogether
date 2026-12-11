package com.newyear.event;

import java.util.Map;
import java.util.WeakHashMap;

import com.newyear.config.NewYearConfig;
import com.newyear.registry.ModContent;
import com.newyear.registry.ModEntityTypes;
import com.newyear.entity.SantaSleighEntity;
import com.newyear.block.StockingBlock;
import com.newyear.block.entity.StockingBlockEntity;
import com.newyear.block.IcicleBlock;
import com.newyear.block.SnowyGrassBlock;
import com.newyear.block.WindowFrostBlock;
import com.newyear.weather.WinterWorldTracker;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerTickEvents;
import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.core.registries.Registries;
import net.minecraft.server.level.ServerLevel;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.clock.WorldClocks;
import net.minecraft.world.entity.EntitySpawnReason;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.Mob;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.phys.Vec3;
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
    private static final Map<ServerLevel, Long> LAST_STOCKING_DAY = new WeakHashMap<>();
    private static final Map<ServerLevel, Long> NEXT_SANTA_DAY = new WeakHashMap<>();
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

        tickStockings(level);
        tickSantaFlyby(level);
        if (level.getGameTime() % 1_200L == 0L && NewYearConfig.COMMON.mobSantaHatChance > 0.0) {
            for (ServerPlayer player : level.players()) {
                addSantaHatsNear(level, player, NewYearConfig.COMMON.mobSantaHatChance);
            }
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

        int frostInterval = Math.max(20, config.windowFrostTickInterval);
        if (config.naturalWindowFrost && now % frostInterval == 0L && !level.players().isEmpty()) {
            for (ServerPlayer player : level.players()) {
                growWindowFrostNear(level, player, config.windowFrostCheckRadius, config.windowFrostAttemptsPerPlayer);
            }
        }

        boolean iciclesAllowed = cycle.snowing || config.naturalIciclesDuringPause;
        int icicleInterval = Math.max(20, config.icicleTickInterval);
        if (iciclesAllowed && now % icicleInterval == 0L && !level.players().isEmpty()) {
            for (ServerPlayer player : level.players()) {
                growIciclesNear(level, player, config.icicleCheckRadius, config.icicleAttemptsPerPlayer);
            }
        }
    }

    /**
     * Checks the Overworld clock (not raw server ticks) and occasionally sends a
     * sleigh across the loaded player area during the night.
     */
    /**
     * Gives a small number of nearby non-player mobs a Santa hat, but never
     * replaces their existing head equipment.
     */
    private static void addSantaHatsNear(ServerLevel level, ServerPlayer player, double chance) {
        var hat = ModContent.item("santa_hat");
        if (hat == null) return;

        var nearby = level.getEntitiesOfClass(
                LivingEntity.class,
                player.getBoundingBox().inflate(24.0),
                entity -> !(entity instanceof Player)
                        && entity.isAlive()
                        && entity.getItemBySlot(EquipmentSlot.HEAD).isEmpty()
        );
        int checked = Math.min(nearby.size(), 48);
        for (int index = 0; index < checked; index++) {
            LivingEntity mob = nearby.get(index);
            if (level.getRandom().nextDouble() <= chance) {
                mob.setItemSlot(EquipmentSlot.HEAD, new ItemStack(hat));
                if (mob instanceof Mob mobEntity) {
                    mobEntity.setDropChance(EquipmentSlot.HEAD, 0.0F);
                }
            }
        }
    }

    private static void tickSantaFlyby(ServerLevel level) {
        NewYearConfig.CommonData config = NewYearConfig.COMMON;
        if (!config.enableSantaFlyby || level.players().isEmpty()) return;

        long clockTicks = level.clockManager()
                .getInstance(level.registryAccess().lookupOrThrow(Registries.WORLD_CLOCK)
                        .getOrThrow(WorldClocks.OVERWORLD))
                .totalTicks();
        long day = clockTicks / 24_000L;
        long timeOfDay = Math.floorMod(clockTicks, 24_000L);
        if (timeOfDay < 13_000L || timeOfDay > 23_000L) return;

        long nextDay = NEXT_SANTA_DAY.computeIfAbsent(level, ignored ->
                day + randomNightInterval(level, config.santaFlybyMinNights, config.santaFlybyMaxNights));
        if (day < nextDay) return;

        if (level.getRandom().nextDouble() <= config.santaFlybyNightChance) {
            spawnSantaSleigh(level, config);
            NEXT_SANTA_DAY.put(level,
                    day + randomNightInterval(level, config.santaFlybyMinNights, config.santaFlybyMaxNights));
        } else {
            // A missed chance is retried on the next night, not every tick this night.
            NEXT_SANTA_DAY.put(level, day + 1L);
        }
    }

    private static int randomNightInterval(ServerLevel level, int min, int max) {
        int lower = Math.max(1, min);
        int upper = Math.max(lower, max);
        return lower + level.getRandom().nextInt(upper - lower + 1);
    }

    private static void spawnSantaSleigh(ServerLevel level, NewYearConfig.CommonData config) {
        ServerPlayer player = level.players().get(level.getRandom().nextInt(level.players().size()));
        BlockPos ground = level.getHeightmapPos(Heightmap.Types.MOTION_BLOCKING_NO_LEAVES, player.blockPosition());
        int y = Math.min(level.getMaxY() - 8, ground.getY() + config.santaFlybyAltitudeAboveGround);
        int direction = level.getRandom().nextBoolean() ? 1 : -1;
        double startX = player.getX() - direction * 92.0;
        double endX = player.getX() + direction * 92.0;
        double startZ = player.getZ() + (level.getRandom().nextDouble() - 0.5) * 22.0;
        double endZ = player.getZ() + (level.getRandom().nextDouble() - 0.5) * 22.0;
        Vec3 routeStart = new Vec3(startX, y, startZ);
        Vec3 controlOne = new Vec3(player.getX() - direction * 34.0, y + 14.0, startZ + (endZ - startZ) * 0.25);
        Vec3 controlTwo = new Vec3(player.getX() + direction * 34.0, y + 14.0, startZ + (endZ - startZ) * 0.75);
        Vec3 routeEnd = new Vec3(endX, y, endZ);
        BlockPos spawnPos = BlockPos.containing(startX, y, startZ);

        int minGifts = Math.max(0, config.santaMinGiftDrops);
        int maxGifts = Math.max(minGifts, config.santaMaxGiftDrops);
        int gifts = minGifts + (maxGifts > minGifts
                ? level.getRandom().nextInt(maxGifts - minGifts + 1) : 0);
        SantaSleighEntity sleigh = ModEntityTypes.SANTA_SLEIGH.spawn(
                level, null, spawnPos, EntitySpawnReason.EVENT, true, false
        );
        if (sleigh == null) return;

        sleigh.setYRot(direction > 0 ? 90.0F : -90.0F);
        sleigh.beginBezierFlyby(routeStart, controlOne, controlTwo, routeEnd, 520, config.santaEnableGiftDrops ? gifts : 0);
        level.playSound(null, spawnPos, net.minecraft.sounds.SoundEvents.BELL_BLOCK,
                net.minecraft.sounds.SoundSource.AMBIENT, (float) config.santaHohohoVolume, 0.75F);
    }

    /**
     * Fills empty stockings once per in-game day near active players. Scanning is
     * bounded to the local area and happens only when the day counter advances.
     */
    private static void tickStockings(ServerLevel level) {
        long day = level.getGameTime() / 24_000L;
        int intervalDays = Math.max(1, NewYearConfig.COMMON.stockingLootIntervalDays);
        long lastDay = LAST_STOCKING_DAY.getOrDefault(level, -1L);
        if (day <= lastDay || day % intervalDays != 0L || level.players().isEmpty()) return;
        LAST_STOCKING_DAY.put(level, day);

        var stockingBlock = ModContent.block("gift_stocking");
        if (stockingBlock == null) return;

        for (ServerPlayer player : level.players()) {
            BlockPos center = player.blockPosition();
            BlockPos min = center.offset(-12, -4, -12);
            BlockPos max = center.offset(12, 8, 12);
            for (BlockPos pos : BlockPos.betweenClosed(min, max)) {
                var state = level.getBlockState(pos);
                if (state.is(stockingBlock) && !state.getValue(StockingBlock.FILLED)
                        && level.getBlockEntity(pos) instanceof StockingBlockEntity stocking
                        && stocking.fillDaily(level)) {
                    level.setBlock(pos, state.setValue(StockingBlock.FILLED, true), 3);
                }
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
            level.getServer().setWeatherParameters(0, 24_000, true, false);
        } else {
            level.getServer().setWeatherParameters(24_000, 0, false, false);
        }
    }

    private static void accumulateSnowNear(ServerLevel level, ServerPlayer player, int maxLayers) {
        var random = level.getRandom();
        int radius = 5;
        for (int attempt = 0; attempt < DRIFT_ATTEMPTS_PER_PLAYER; attempt++) {
            int x = player.blockPosition().getX() + random.nextInt(radius * 2 + 1) - radius;
            int z = player.blockPosition().getZ() + random.nextInt(radius * 2 + 1) - radius;
            BlockPos column = new BlockPos(x, level.getMaxY() - 1, z);
            BlockPos ground = level.getHeightmapPos(Heightmap.Types.MOTION_BLOCKING_NO_LEAVES, column);
            BlockPos snowPos = ground.above();

            if (snowPos.getY() >= level.getMaxY()
                    || !WinterWorldTracker.shouldForceSnow(level, snowPos)
                    || level.getBrightness(LightLayer.BLOCK, snowPos) >= 10
                    || isNearHeat(level, snowPos)) {
                continue;
            }

            var current = level.getBlockState(snowPos);
            if (NewYearConfig.COMMON.snowCoversGrass && isSnowCoverablePlant(current)) {
                var floraBlock = ModContent.block("snowy_grass");
                if (floraBlock != null && level.getBlockState(ground).isSolidRender()) {
                    SnowyGrassBlock.FloraType flora = SnowyGrassBlock.floraFor(current);
                    level.setBlock(snowPos, floraBlock.defaultBlockState()
                            .setValue(SnowyGrassBlock.FLORA, flora)
                            .setValue(SnowyGrassBlock.LAYERS, 1), 3);
                }
            } else if (current.is(ModContent.block("snowy_grass"))) {
                int layers = current.getValue(SnowyGrassBlock.LAYERS);
                if (layers < maxLayers) {
                    level.setBlock(snowPos, current.setValue(SnowyGrassBlock.LAYERS, layers + 1), 3);
                }
            } else if (current.isAir() && level.getBlockState(ground).isSolidRender()) {
                level.setBlock(snowPos, Blocks.SNOW.defaultBlockState(), 3);
            } else if (current.is(Blocks.SNOW)) {
                int layers = current.getValue(SnowLayerBlock.LAYERS);
                if (layers < maxLayers) {
                    level.setBlock(snowPos, current.setValue(SnowLayerBlock.LAYERS, layers + 1), 3);
                }
            }
        }
    }

    private static boolean isSnowCoverablePlant(net.minecraft.world.level.block.state.BlockState state) {
        var id = net.minecraft.core.registries.BuiltInRegistries.BLOCK.getKey(state.getBlock());
        if (id == null || !id.getNamespace().equals("minecraft")) return false;
        return switch (id.getPath()) {
            case "short_grass", "tall_grass", "fern", "large_fern", "dead_bush",
                 "dandelion", "poppy", "blue_orchid", "allium", "azure_bluet",
                 "cornflower", "lily_of_the_valley", "oxeye_daisy", "wither_rose",
                 "pink_tulip", "red_tulip", "orange_tulip", "white_tulip",
                 "lilac", "rose_bush", "peony", "sunflower" -> true;
            default -> false;
        };
    }

    private static boolean isGlassOrPane(net.minecraft.world.level.block.state.BlockState state) {
        var id = net.minecraft.core.registries.BuiltInRegistries.BLOCK.getKey(state.getBlock());
        if (id == null) return false;
        String path = id.getPath();
        return path.equals("glass")
                || path.equals("glass_pane")
                || path.endsWith("_stained_glass")
                || path.endsWith("_stained_glass_pane");
    }

    private static void growWindowFrostNear(ServerLevel level, ServerPlayer player, int radius, int attempts) {
        var frostBlock = ModContent.block("window_frost");
        if (frostBlock == null) return;

        var random = level.getRandom();
        int safeRadius = Math.max(2, Math.min(radius, 64));
        int safeAttempts = Math.max(1, Math.min(attempts, 32));

        for (int attempt = 0; attempt < safeAttempts; attempt++) {
            int x = player.blockPosition().getX() + random.nextInt(safeRadius * 2 + 1) - safeRadius;
            int y = player.blockPosition().getY() + random.nextInt(9) - 4;
            int z = player.blockPosition().getZ() + random.nextInt(safeRadius * 2 + 1) - safeRadius;
            if (y < level.getMinY() || y >= level.getMaxY()) continue;

            BlockPos glassPos = new BlockPos(x, y, z);
            var glassState = level.getBlockState(glassPos);
            if (!isGlassOrPane(glassState)) continue;

            if (!WinterWorldTracker.shouldForceSnow(level, glassPos)) continue;

            if (NewYearConfig.COMMON.windowFrostMeltsNearHeat) {
                boolean nearHeat = isNearHeat(level, glassPos);
                for (Direction face : Direction.values()) {
                    BlockPos existingFrost = glassPos.relative(face);
                    if (level.getBlockState(existingFrost).is(frostBlock) && (nearHeat || isNearHeat(level, existingFrost))) {
                        level.destroyBlock(existingFrost, false);
                    }
                }
                if (nearHeat) continue;
            }

            Direction outward = Direction.values()[random.nextInt(Direction.values().length)];
            BlockPos frostPos = glassPos.relative(outward);
            if (!level.isEmptyBlock(frostPos)) continue;
            if (NewYearConfig.COMMON.windowFrostMeltsNearHeat && isNearHeat(level, frostPos)) continue;

            var frostState = frostBlock.defaultBlockState().setValue(WindowFrostBlock.FACING, outward.getOpposite());
            level.setBlock(frostPos, frostState, 3);
        }
    }

    private static void growIciclesNear(ServerLevel level, ServerPlayer player, int radius, int attempts) {
        var icicle = ModContent.block("icicle");
        if (icicle == null) return;

        var random = level.getRandom();
        int safeRadius = Math.max(2, Math.min(radius, 64));
        int safeAttempts = Math.max(1, Math.min(attempts, 32));

        for (int attempt = 0; attempt < safeAttempts; attempt++) {
            int x = player.blockPosition().getX() + random.nextInt(safeRadius * 2 + 1) - safeRadius;
            int z = player.blockPosition().getZ() + random.nextInt(safeRadius * 2 + 1) - safeRadius;
            int y = player.blockPosition().getY() + 2 + random.nextInt(7);
            if (y < level.getMinY() || y >= level.getMaxY()) continue;

            BlockPos target = new BlockPos(x, y, z);
            BlockPos ceiling = target.above();
            if (!WinterWorldTracker.shouldForceSnow(level, target)
                    || !level.isEmptyBlock(target)
                    || !level.getBlockState(ceiling).isSolidRender()
                    || level.getBrightness(LightLayer.BLOCK, target) >= 10
                    || isNearHeat(level, target)) {
                continue;
            }

            level.setBlock(target, icicle.defaultBlockState()
                    .setValue(IcicleBlock.THICKNESS, IcicleBlock.Thickness.BASE), 3);
            BlockPos middle = target.below();
            BlockPos frustum = middle.below();
            BlockPos tip = frustum.below();
            if (middle.getY() >= level.getMinY() && level.isEmptyBlock(middle)) {
                level.setBlock(middle, icicle.defaultBlockState()
                        .setValue(IcicleBlock.THICKNESS, IcicleBlock.Thickness.MIDDLE), 3);
            }
            if (frustum.getY() >= level.getMinY() && level.isEmptyBlock(frustum)) {
                level.setBlock(frustum, icicle.defaultBlockState()
                        .setValue(IcicleBlock.THICKNESS, IcicleBlock.Thickness.FRUSTUM), 3);
            }
            if (tip.getY() >= level.getMinY() && level.isEmptyBlock(tip)) {
                level.setBlock(tip, icicle.defaultBlockState()
                        .setValue(IcicleBlock.THICKNESS, IcicleBlock.Thickness.TIP), 3);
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
