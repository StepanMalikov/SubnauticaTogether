# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

This project is being developed from scratch and does not use Nitrox source code. Its networking layer does not depend on Steamworks or Epic Online Services, with a goal of supporting Steam, Epic Games, and standalone installations. Compatibility with every game build has not yet been verified; see [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Current status: 0.1.3 - remote player presence prototype

The first milestone adds:
- A BepInEx plugin entry point.
- A small in-game lobby panel.
- Host a room on UDP port `27015`.
- Join a host by IP address and an 8-character room code.
- A three-player room limit (host + two clients).
- Basic connection status and player-count messages.
- A generated room code to keep random players from joining a hosted lobby.
- Basic remote position and yaw relay at 10 updates per second.
- Temporary capsule representations for other players, with smoothing.

**Important:** this is an early multiplayer prototype. It relays basic player position and yaw and displays debug capsules, but it does not yet use the real player model/animations or synchronize inventory, creatures, bases, vehicles, or shared world state. The standalone network assembly builds successfully in GitHub Actions, including a local host-client pose relay smoke test. The in-game plugin still requires a local build against the installed Subnautica and BepInEx assemblies. The game plugin itself still needs to be compiled and tested against an actual Subnautica + BepInEx installation.

## Build

See [docs/BUILDING.md](docs/BUILDING.md) for requirements and commands.

## Roadmap

See [docs/ROADMAP.md](docs/ROADMAP.md).

## Planned architecture

- Host-authoritative shared world state.
- Versioned network messages.
- Stable player IDs.
- Separate systems for player presence, world objects, inventory, creatures, construction, and vehicles.
- Three players maximum, including the host.

The first prototype uses direct IP/UDP. Internet matchmaking and NAT traversal are not part of milestone 0.1.
