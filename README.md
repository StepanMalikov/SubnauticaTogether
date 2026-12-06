# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

## Current status: 0.4.0 - entity replication transport foundation

The current prototype includes:
- BepInEx plugin with main-menu multiplayer entry and lobby panel.
- Direct IP/UDP lobby with an 8-character room code and a three-player limit.
- Automatic IPv4 adapter detection, including Radmin VPN.
- Player position/yaw and estimated velocity relay at 10 updates per second.
- Remote avatar creation attempts to clone the game's own `body` hierarchy instead of spawning a capsule; clone discovery and appearance still require in-game verification.
- Remote avatar Animator receives locomotion speed and axis parameters derived from replicated velocity.
- Remote avatar clones disable colliders, freeze rigidbodies and disable copied gameplay scripts while preserving Animator components.
- Disconnect handling removes departed remote avatars on the host and clears remote session visuals when a client loses its host connection.
- Network smoke tests cover peer departure and host-loss notifications.
- Beacon and creature sightings reported by each player, merged and redistributed by the host.
- Host-relayed creature position sightings, sampled near each player and shared with the room.
- A simple shared local radar/map window showing the local player, beacon markers, and creature sightings.
- A host-authoritative replicated-entity protocol with stable session IDs, typed entity kinds, spawn/state/despawn operations, per-entity sequence numbers, transforms, velocity, animation-state fields and bounded payloads.
- Reliable lifecycle delivery and sequenced state updates.
- Client interaction requests that are checked against the host's tracked entity registry.
- Late-join replay of tracked entity states.
- Network smoke tests covering entity spawn-state delivery and interaction requests.

**Important limitations:** this is still not a full shared Subnautica world. The new entity protocol is transport infrastructure; the player adapter currently attempts to clone the original body and drives basic locomotion Animator floats from replicated velocity, but does not yet synchronize swim/underwater state, aiming, tools, damage or equipment; it also remains unverified in-game. No adapter yet replicates real creature AI, or synchronize inventory, construction, vehicles, story, time or saves. Creature representations remain debug markers; the remote player visual is now an attempted clone of the original body rather than a capsule, pending runtime verification. The host can publish entity states and clients can request interactions, but the game plugin does not yet translate real Subnautica actions into those messages. The plugin still needs in-game testing against the target Subnautica build. CI compiles against compile-only API stubs and runs a local network smoke test; it is not proof of runtime compatibility.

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

## Architecture and roadmap

See [docs/ENTITY_REPLICATION.md](docs/ENTITY_REPLICATION.md) for the network contract and missing game adapters, and [docs/ROADMAP.md](docs/ROADMAP.md) for milestones.
