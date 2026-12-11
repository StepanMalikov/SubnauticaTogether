# Frost & Hearth — Fabric 26.3

Compatibility port of Frost & Hearth from Minecraft 1.21.1 to Minecraft 26.3.

## Toolchain
- Minecraft 26.3
- Fabric Loader 0.20.1
- Fabric API 0.169.0+26.3
- Fabric Loom 1.19-SNAPSHOT
- Java 25 / Gradle 9.8.2

## Build
Install JDK 25 and Gradle 9.8.2, then run `gradle clean build`. The mod JAR is written to `build/libs/`.

## Port plan
The old Subnautica Together files are removed from this branch. The original `main` branch is retained as a backup. This first milestone establishes the 26.3 project and initial content registration. Remaining migration work includes winter weather, custom block and entity logic, renderers, screens, networking, world generation, configuration, recipes, loot tables, and the original assets.

## Original feature set
- Winter atmosphere, snowfall, snow cover, frost, icicles, footprints and mist
- Reindeer, Rudolph variant, sleds and Santa flybys
- Gift boxes, stockings and winter cabin loot
- Holiday decorations, forest spruce, snow globe and snowman
- Festive food, wearable Santa hats, sparklers and party poppers
