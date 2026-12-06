# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

## Current status: 0.3.0 - shared beacon map and creature sightings prototype

The current prototype includes:
- BepInEx plugin with main-menu multiplayer entry and lobby panel.
- Direct IP/UDP lobby with an 8-character room code and a three-player limit.
- Automatic IPv4 adapter detection, including Radmin VPN.
- Player position/yaw relay at 10 updates per second.
- Beacon and creature sightings reported by each player, merged and redistributed by the host.
- Host-relayed creature position sightings, sampled near each player and shared with the room.
- A simple shared local radar/map window showing the local player, beacon markers, and creature sightings.
- Remote marker visuals are non-interactive visual proxies.

**Important limitations:** this is not yet a full shared Subnautica world. Creature proxies do not have AI, health, attacks, collision, loot, or interaction; creature movement is represented by periodic position updates from the host. The map is a local 500-metre radar around the player, not a synchronized full PDA map or shared terrain exploration. Inventory, creature damage/death, spawning/despawning, bases, vehicles, and shared saves are not synchronized. The plugin still needs in-game testing against the target Subnautica build. CI compiles against compile-only API stubs and is not proof of runtime compatibility.

## Windows installer

The repository includes a self-contained Windows installer project in `installer/`. The GitHub Actions workflow builds:
- `SubnauticaTogetherSetup.exe` - a standalone installer; the friend does not need .NET SDK.
- `SubnauticaTogether-Mod.zip` - the three required plugin DLL files.

The installer searches common Steam/Epic locations, allows manual folder selection, checks for BepInEx, downloads a Subnautica BepInEx pack if missing, downloads the current mod package, verifies files, retries failed downloads, and preserves backups before replacing an existing mod folder. It writes progress and errors into its log.

The latest installer and mod package are attached to the GitHub release tagged `setup-latest`:
https://github.com/StepanMalikov/SubnauticaTogether/releases/tag/setup-latest

**Note:** no installer can guarantee that every failure will fix itself. Network outages, unsupported game builds, missing permissions, antivirus interference, or corrupted game files may still require manual action.

## Build the mod manually

See [docs/BUILDING.md](docs/BUILDING.md).

## Compatibility

The mod uses direct IP/UDP networking and does not depend on Steamworks or Epic Online Services. Players still need compatible Subnautica builds and matching mod protocol versions. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Roadmap

See [docs/ROADMAP.md](docs/ROADMAP.md).
