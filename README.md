# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

## Current status: 0.2.0 - main-menu multiplayer entry and lobby interface

The current prototype includes:
- BepInEx plugin with an in-game lobby panel.
- Automatic detection of active IPv4 adapters, including Radmin VPN when its adapter is active.
- Selectable host IP; the UDP server binds to the selected local IPv4 interface.
- Join by host IP and 8-character room code.
- Three-player limit (host + two clients).
- Basic player position/yaw relay and temporary debug capsules.

**Important:** this is an early prototype. It does not yet synchronize inventory, creatures, bases, vehicles, or shared world state. The full plugin still needs in-game testing against the target Subnautica build. CI compiles it against compile-only API stubs, so that build is not proof of runtime compatibility with every game version.

## Windows installer

The repository includes a self-contained Windows installer project in `installer/`. The GitHub Actions workflow builds:
- `SubnauticaTogetherSetup.exe` - a standalone installer; the friend does not need .NET SDK.
- `SubnauticaTogether-Mod.zip` - the three required plugin DLL files.

The installer searches common Steam/Epic locations, allows manual folder selection, checks for BepInEx, downloads a Subnautica BepInEx pack if missing, downloads the current mod package, verifies files, retries failed downloads, and preserves backups before replacing an existing mod folder. It writes progress and errors into its log.

The latest installer and mod package are attached to the GitHub release tagged `setup-latest`:
https://github.com/StepanMalikov/SubnauticaTogether/releases/tag/setup-latest

**Note:** no installer can guarantee that every failure will fix itself. Network outages, unsupported game builds, missing permissions, antivirus interference, or corrupted game files may still require manual action. The installer avoids deleting existing files without backups.

## Build the mod manually

See [docs/BUILDING.md](docs/BUILDING.md).

## Compatibility

The mod uses direct IP/UDP networking and does not depend on Steamworks or Epic Online Services. Players still need compatible Subnautica builds and matching mod protocol versions. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Roadmap

See [docs/ROADMAP.md](docs/ROADMAP.md).
