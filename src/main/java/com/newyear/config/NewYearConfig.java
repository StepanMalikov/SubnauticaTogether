package com.newyear.config;

import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.function.Supplier;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import net.fabricmc.loader.api.FabricLoader;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Persistent common and client configuration for Frost & Hearth.
 * The file format is deliberately simple so it can be edited without a
 * separate configuration screen.
 */
public final class NewYearConfig {
    private static final Logger LOGGER = LoggerFactory.getLogger("Frost & Hearth");
    private static final Gson GSON = new GsonBuilder().setPrettyPrinting().create();
    private static final Path COMMON_FILE = FabricLoader.getInstance().getConfigDir().resolve("frost-and-hearth.json");
    private static final Path CLIENT_FILE = FabricLoader.getInstance().getConfigDir().resolve("frost-and-hearth-client.json");

    public static volatile CommonData COMMON = new CommonData();
    public static volatile ClientData CLIENT = new ClientData();

    private NewYearConfig() {}

    public static synchronized void load() {
        COMMON = readOrCreate(COMMON_FILE, CommonData.class, CommonData::new);
        CLIENT = readOrCreate(CLIENT_FILE, ClientData.class, ClientData::new);
        COMMON.normalize();
        CLIENT.normalize();
    }

    public static synchronized boolean reloadCommonFromDisk() {
        try {
            COMMON = readOrCreate(COMMON_FILE, CommonData.class, CommonData::new);
            COMMON.normalize();
            return true;
        } catch (RuntimeException exception) {
            LOGGER.error("Could not reload common config", exception);
            return false;
        }
    }

    private static <T> T readOrCreate(Path path, Class<T> type, Supplier<T> defaults) {
        try {
            Files.createDirectories(path.getParent());
            if (Files.notExists(path)) {
                T value = defaults.get();
                write(path, value);
                return value;
            }

            String json = Files.readString(path);
            T value = GSON.fromJson(json, type);
            if (value == null) {
                value = defaults.get();
            }
            write(path, value);
            return value;
        } catch (IOException | RuntimeException exception) {
            LOGGER.error("Could not read config file {}; defaults will be used", path, exception);
            T value = defaults.get();
            try {
                write(path, value);
            } catch (RuntimeException ignored) {
                LOGGER.warn("Could not write default config file {}", path);
            }
            return value;
        }
    }

    private static void write(Path path, Object value) {
        try {
            Files.createDirectories(path.getParent());
            Files.writeString(path, GSON.toJson(value));
        } catch (IOException exception) {
            throw new IllegalStateException("Failed to write config " + path, exception);
        }
    }

    public static final class CommonData {
        public boolean eternalSnowEverywhereExceptDesert = true;
        public boolean enableForcedOvercast = true;
        public int snowDurationMinTicks = 12_000;
        public int snowDurationMaxTicks = 24_000;
        public int clearPauseMinTicks = 2_400;
        public int clearPauseMaxTicks = 6_000;
        public boolean snowNeverMelts = true;
        public boolean enableSnowdrifts = true;
        public int maxSnowdriftLayers = 8;
        public boolean snowCoversGrass = true;
        public boolean naturalWindowFrost = true;
        public boolean windowFrostMeltsNearHeat = true;
        public int windowFrostTickInterval = 200;
        public int windowFrostCheckRadius = 16;
        public int windowFrostAttemptsPerPlayer = 6;
        public boolean naturalIciclesDuringPause = true;
        public int icicleTickInterval = 400;
        public int icicleCheckRadius = 16;
        public int icicleAttemptsPerPlayer = 4;
        public double mobSantaHatChance = 0.08;
        public int stockingLootIntervalDays = 1;
        public boolean iciclesFallOnStepAbove = true;
        public boolean giftBoxRecipientLock = false;
        public boolean enableSantaFlyby = true;
        public int santaFlybyMinNights = 3;
        public int santaFlybyMaxNights = 6;
        public double santaFlybyNightChance = 0.65;
        public int santaFlybyAltitudeAboveGround = 36;
        public double santaHohohoVolume = 0.8;
        public int santaHohohoCount = 2;
        public boolean santaEnableGiftDrops = true;
        public int santaMinGiftDrops = 3;
        public int santaMaxGiftDrops = 7;
        public boolean santaFillStockings = true;
        public int santaMaxStockingsPerFlyby = 5;
        public boolean sereneSeasonsSantaWinterOnly = true;
        public boolean sereneSeasonsWinterEffectsOnly = false;

        private void normalize() {
            snowDurationMinTicks = clamp(snowDurationMinTicks, 1_200, 240_000);
            snowDurationMaxTicks = clamp(snowDurationMaxTicks, snowDurationMinTicks, 480_000);
            clearPauseMinTicks = clamp(clearPauseMinTicks, 200, 120_000);
            clearPauseMaxTicks = clamp(clearPauseMaxTicks, clearPauseMinTicks, 240_000);
            maxSnowdriftLayers = clamp(maxSnowdriftLayers, 1, 8);
            windowFrostTickInterval = clamp(windowFrostTickInterval, 20, 24_000);
            windowFrostCheckRadius = clamp(windowFrostCheckRadius, 2, 64);
            windowFrostAttemptsPerPlayer = clamp(windowFrostAttemptsPerPlayer, 1, 32);
            icicleTickInterval = clamp(icicleTickInterval, 20, 24_000);
            icicleCheckRadius = clamp(icicleCheckRadius, 2, 64);
            icicleAttemptsPerPlayer = clamp(icicleAttemptsPerPlayer, 1, 32);
            mobSantaHatChance = clamp(mobSantaHatChance, 0.0, 1.0);
            stockingLootIntervalDays = clamp(stockingLootIntervalDays, 1, 30);
            santaFlybyMinNights = clamp(santaFlybyMinNights, 1, 30);
            santaFlybyMaxNights = clamp(santaFlybyMaxNights, santaFlybyMinNights, 60);
            santaFlybyNightChance = clamp(santaFlybyNightChance, 0.0, 1.0);
            santaFlybyAltitudeAboveGround = clamp(santaFlybyAltitudeAboveGround, 12, 128);
            santaHohohoVolume = clamp(santaHohohoVolume, 0.0, 2.0);
            santaHohohoCount = clamp(santaHohohoCount, 0, 8);
            santaMinGiftDrops = clamp(santaMinGiftDrops, 0, 32);
            santaMaxGiftDrops = clamp(santaMaxGiftDrops, santaMinGiftDrops, 64);
            santaMaxStockingsPerFlyby = clamp(santaMaxStockingsPerFlyby, 0, 32);
        }
    }

    public static final class ClientData {
        public boolean enableGroundMist = true;
        public boolean enableBreathVapor = true;
        public boolean enableFootprints = true;
        public boolean enableNightSleighBells = true;
        public boolean enableWinterFogTint = true;
        public boolean enableSnowGlobeParticles = true;
    }

    private static int clamp(int value, int min, int max) {
        return Math.max(min, Math.min(max, value));
    }

    private static double clamp(double value, double min, double max) {
        if (!Double.isFinite(value)) return min;
        return Math.max(min, Math.min(max, value));
    }
}
