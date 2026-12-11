package com.newyear.client;

import com.newyear.config.NewYearConfig;
import com.newyear.weather.WinterWorldTracker;
import com.newyear.client.GiftBoxScreen;
import com.newyear.registry.ModEntityTypes;
import com.newyear.menu.ModMenuTypes;
import net.minecraft.client.model.geom.ModelLayers;
import net.minecraft.client.renderer.entity.BoatRenderer;
import net.minecraft.client.renderer.entity.EntityRenderers;
import net.minecraft.client.gui.screens.MenuScreens;
import net.minecraft.client.renderer.entity.HorseRenderer;
import net.fabricmc.api.ClientModInitializer;
import net.fabricmc.fabric.api.client.event.lifecycle.v1.ClientTickEvents;
import net.minecraft.core.BlockPos;
import net.minecraft.core.particles.ParticleTypes;
import net.minecraft.world.entity.player.Player;
import net.minecraft.world.level.Level;
import net.minecraft.world.level.block.Blocks;

/** Lightweight client-only winter ambience. Gameplay/world changes remain server-authoritative. */
public final class ClientSetup implements ClientModInitializer {
    private static int breathCooldown;
    private static int mistCooldown;
    private static int snowCooldown;
    private static double lastX;
    private static double lastZ;
    private static double footstepDistance;

    @Override
    public void onInitializeClient() {
        EntityRenderers.register(ModEntityTypes.REINDEER, HorseRenderer::new);
        MenuScreens.register(ModMenuTypes.GIFT_BOX, GiftBoxScreen::new);
        EntityRenderers.register(ModEntityTypes.SLED,
                context -> new BoatRenderer(context, ModelLayers.OAK_BOAT));
        EntityRenderers.register(ModEntityTypes.SANTA_SLEIGH,
                context -> new BoatRenderer(context, ModelLayers.OAK_BOAT));
        ClientTickEvents.END_CLIENT_TICK.register(client -> {
            if (client.level == null || client.player == null) {
                breathCooldown = 0;
                mistCooldown = 0;
                snowCooldown = 0;
                footstepDistance = 0;
                return;
            }

            Player player = client.player;
            Level level = client.level;
            BlockPos feet = player.blockPosition();
            boolean winter = WinterWorldTracker.isWinterAtmosphereAt(level, feet);
            boolean outdoors = level.canSeeSky(feet.above());
            boolean cold = winter && level.getBiome(feet).value().getBaseTemperature() < 0.8F;
            boolean activeSnow = level.isRaining();

            if (winter && outdoors && activeSnow && snowCooldown-- <= 0) {
                spawnSnowfall(level, player);
                snowCooldown = 1;
            }

            if (NewYearConfig.CLIENT.enableBreathVapor && cold && outdoors && breathCooldown-- <= 0) {
                spawnBreath(level, player);
                breathCooldown = 38 + level.getRandom().nextInt(24);
            }

            long timeOfDay = Math.floorMod(level.getDefaultClockTime(), 24_000L);
            boolean night = timeOfDay >= 13_000L && timeOfDay < 23_000L;
            if (NewYearConfig.CLIENT.enableGroundMist && winter && outdoors && activeSnow
                    && night && mistCooldown-- <= 0) {
                level.addParticle(ParticleTypes.CLOUD,
                        player.getX() + (level.getRandom().nextDouble() - 0.5) * 3.0,
                        player.getY() + 0.15,
                        player.getZ() + (level.getRandom().nextDouble() - 0.5) * 3.0,
                        0.0, 0.005, 0.0);
                mistCooldown = 12;
            }

            if (NewYearConfig.CLIENT.enableFootprints && cold && player.onGround()) {
                tickFootsteps(level, player);
            }
        });
    }

    private static void spawnSnowfall(Level level, Player player) {
        for (int i = 0; i < 3; i++) {
            double x = player.getX() + (level.getRandom().nextDouble() - 0.5) * 14.0;
            double y = player.getY() + 5.0 + level.getRandom().nextDouble() * 7.0;
            double z = player.getZ() + (level.getRandom().nextDouble() - 0.5) * 14.0;
            level.addParticle(ParticleTypes.SNOWFLAKE, x, y, z,
                    (level.getRandom().nextDouble() - 0.5) * 0.015,
                    -0.025 - level.getRandom().nextDouble() * 0.025,
                    (level.getRandom().nextDouble() - 0.5) * 0.015);
        }
    }

    private static void spawnBreath(Level level, Player player) {
        var look = player.getLookAngle();
        double x = player.getX() + look.x * 0.28;
        double y = player.getY() + player.getEyeHeight() * 0.82;
        double z = player.getZ() + look.z * 0.28;
        level.addParticle(ParticleTypes.CLOUD, x, y, z,
                look.x * 0.012, 0.008, look.z * 0.012);
    }

    private static void tickFootsteps(Level level, Player player) {
        double x = player.getX();
        double z = player.getZ();
        double dx = x - lastX;
        double dz = z - lastZ;
        lastX = x;
        lastZ = z;

        double speed = Math.sqrt(dx * dx + dz * dz);
        if (speed < 0.001 || speed > 0.8) return;
        footstepDistance += speed;
        if (footstepDistance < 0.72) return;
        footstepDistance = 0;

        BlockPos below = player.blockPosition().below();
        var floor = level.getBlockState(below);
        if (floor.is(Blocks.SNOW) || floor.is(Blocks.SNOW_BLOCK) || floor.is(Blocks.POWDER_SNOW)) {
            level.addParticle(ParticleTypes.SNOWFLAKE,
                    x + (level.getRandom().nextDouble() - 0.5) * 0.18,
                    player.getY() + 0.035,
                    z + (level.getRandom().nextDouble() - 0.5) * 0.18,
                    0.0, 0.015, 0.0);
        }
    }
}
