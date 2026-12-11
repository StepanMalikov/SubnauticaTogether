package com.newyear.command;

import com.mojang.brigadier.CommandDispatcher;
import com.newyear.config.NewYearConfig;
import com.newyear.event.WinterServerEvents;
import net.fabricmc.fabric.api.command.v2.CommandRegistrationCallback;
import net.minecraft.commands.CommandBuildContext;
import net.minecraft.commands.CommandSourceStack;
import net.minecraft.commands.Commands;
import net.minecraft.network.chat.Component;
import net.minecraft.server.permissions.Permission;
import net.minecraft.server.permissions.PermissionLevel;
import net.minecraft.server.level.ServerLevel;

/** Administrative controls for diagnosing and operating the winter systems. */
public final class NewYearCommands {
    private NewYearCommands() {}

    public static void register() {
        CommandRegistrationCallback.EVENT.register((dispatcher, context, selection) -> registerCommands(dispatcher));
    }

    private static void registerCommands(CommandDispatcher<CommandSourceStack> dispatcher) {
        dispatcher.register(Commands.literal("newyear")
                .requires(source -> source.permissions().hasPermission(new Permission.HasCommandLevel(PermissionLevel.byId(2))))
                .then(Commands.literal("status").executes(context -> showStatus(context.getSource())))
                .then(Commands.literal("weather")
                        .then(Commands.literal("snow").executes(context -> setWeather(context.getSource(), true)))
                        .then(Commands.literal("pause").executes(context -> setWeather(context.getSource(), false)))
                )
                .then(Commands.literal("reload").executes(context -> reloadConfig(context.getSource())))
        );
    }

    private static int showStatus(CommandSourceStack source) {
        ServerLevel level = source.getLevel();
        boolean snowing = WinterServerEvents.isSnowing(level);
        source.sendSuccess(() -> Component.literal(
                "Frost & Hearth: " + (snowing ? "winter snowfall" : "clear pause")
                + " | winter biome checks: " + (NewYearConfig.COMMON.eternalSnowEverywhereExceptDesert ? "on" : "off")
                + " | snow accumulation: " + (NewYearConfig.COMMON.enableSnowdrifts ? "on" : "off")
        ), false);
        return 1;
    }

    private static int setWeather(CommandSourceStack source, boolean snowing) {
        WinterServerEvents.forceWeather(source.getLevel(), snowing);
        source.sendSuccess(() -> Component.literal(
                snowing ? "Frost & Hearth: snowfall started." : "Frost & Hearth: clear pause started."
        ), true);
        return 1;
    }

    private static int reloadConfig(CommandSourceStack source) {
        boolean loaded = NewYearConfig.reloadCommonFromDisk();
        source.sendSuccess(() -> Component.literal(
                loaded ? "Frost & Hearth configuration reloaded." : "Could not reload Frost & Hearth configuration."
        ), false);
        return loaded ? 1 : 0;
    }
}
