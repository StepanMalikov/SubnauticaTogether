# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

This project is being developed from scratch and does not use Nitrox source code. Its networking layer does not depend on Steamworks or Epic Online Services, with a goal of supporting Steam, Epic Games, and standalone installations. Compatibility with every game build has not yet been verified; see [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Current status: 0.1.1 - split network prototype with CI

The first milestone adds:
- A BepInEx plugin entry point.
- A small in-game lobby panel.
- Host a room on UDP port `27015`.
- Join a host by IP address.
- A three-player room limit (host + two clients).
- Basic connection status and player-count messages.

**Important:** this is only the networking/lobby foundation. It does not yet synchronize player bodies, movement, inventory, creatures, bases, vehicles, or the world. The standalone network assembly now has a GitHub Actions build check. The first CI pass exposed two LiteNetLib API mismatches; these have been corrected and the build is being rechecked. The game plugin itself still needs to be compiled and tested against an actual Subnautica + BepInEx installation.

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
