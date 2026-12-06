# Game build compatibility

Subnautica Together does not use Steamworks, Epic Online Services, platform matchmaking, or store-specific authentication. Its lobby transport is direct IP over UDP, so the network layer is platform-independent.

## Supported installation types

The project aims to support Steam, Epic Games, and standalone installations, including legally obtained DRM-free copies. Each player must have a working copy of Subnautica and install the mod separately. The mod does not bypass DRM, modify license checks, or provide game files.

## Why builds can still differ

Different game releases or repacks may contain different Unity engine versions, managed game assemblies, BepInEx compatibility, and Subnautica gameplay APIs.

## Compatibility strategy

1. Keep the network protocol independent of game APIs.
2. Detect and log the Unity version and available game assemblies at startup.
3. Keep game integration behind small adapter classes.
4. Test each supported game build before declaring it compatible.
5. Reject incompatible network protocol versions with a readable message.

## Current status

The 0.1 prototype has platform-independent UDP lobby code, but it has not yet been compiled and tested against multiple Subnautica distributions. The compatibility goal is not a verified compatibility claim yet.
