# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

## Current status: 0.5.0 - host-authoritative nearby creature tracking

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
- Beacon sightings are merged and redistributed by the host.
- The host now assigns stable session network IDs to nearby loaded creatures, publishes spawn/state/despawn updates, and replays their latest state to late joiners.
- Clients display host-tracked creature positions on the shared radar; Unity instance IDs stay local and are never sent as network identity.
- Network tests cover stable creature identity, monotonic lifecycle sequence numbers, and despawn after a complete host scan.
- A simple shared local radar/map window showing the local player, beacon markers, and creature sightings.
- A host-authoritative replicated-entity protocol with stable session IDs, typed entity kinds, spawn/state/despawn operations, per-entity sequence numbers, transforms, velocity, animation-state fields and bounded payloads.
- Reliable lifecycle delivery and sequenced state updates.
- Client interaction requests that are checked against the host's tracked entity registry.
- Late-join replay of tracked entity states.
- Network smoke tests covering entity spawn-state delivery and interaction requests.

**Important limitations:** this is still not a full shared Subnautica world. The new entity protocol is transport infrastructure; the player adapter currently attempts to clone the original body and drives basic locomotion Animator floats from replicated velocity, but does not yet synchronize swim/underwater state, aiming, tools, damage or equipment; it also remains unverified in-game. No adapter yet replicates real creature AI, or synchronize inventory, construction, vehicles, story, time or saves. Creature representations remain debug markers, and only creatures currently loaded and found by the host's local game scan are tracked; this is not yet shared creature AI or remote-world simulation; the remote player visual is now an attempted clone of the original body rather than a capsule, pending runtime verification. The host can publish entity states and clients can request interactions, but the game plugin does not yet translate real Subnautica actions into those messages. The plugin still needs in-game testing against the target Subnautica build. CI compiles against compile-only API stubs and runs a local network smoke test; it is not proof of runtime compatibility.

## Windows installer

The repository includes a self-contained Windows installer project in `installer/`. The workflow `.github/workflows/package-installer.yml` builds:
- `SubnauticaTogetherSetup.exe` - a standalone Windows installer; the target PC does not need .NET SDK or .NET Desktop Runtime.
- `SubnauticaTogether-Mod.zip` - the three plugin DLL files.

The installer searches common Steam/Epic locations, allows manual folder selection, checks for BepInEx, downloads Tobey's Subnautica BepInEx pack if missing, downloads the mod package, validates archives and required files, retries failed downloads, and preserves backups before replacing an existing mod folder. It requests administrator permission because Steam libraries may be inside protected folders.

The workflow publishes both files to the GitHub release tagged `setup-latest` after a successful packaging run:
https://github.com/StepanMalikov/SubnauticaTogether/releases/tag/setup-latest

The plugin in this automated package is compiled against compile-only game API stubs. That confirms source compatibility with the stubs, not runtime compatibility with every Subnautica build. Test the installed mod in-game before relying on multiplayer features.

**Note:** no installer can guarantee that every failure will fix itself. Network outages, unsupported game builds, missing permissions, antivirus interference, or corrupted game files may still require manual action.

## Build the mod manually

See [docs/BUILDING.md](docs/BUILDING.md).

## Compatibility

The mod uses direct IP/UDP networking and does not depend on Steamworks or Epic Online Services. Players still need compatible Subnautica builds and matching mod protocol versions. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Architecture and roadmap

See [docs/ENTITY_REPLICATION.md](docs/ENTITY_REPLICATION.md) for the network contract and missing game adapters, and [docs/ROADMAP.md](docs/ROADMAP.md) for milestones.
