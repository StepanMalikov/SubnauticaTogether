# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

This project is being developed from scratch and does not use Nitrox source code.

## Current status: 0.1.0 - lobby prototype

The first milestone adds:
- A BepInEx plugin entry point.
- A small in-game lobby panel.
- Host a room on UDP port `27015`.
- Join a host by IP address.
- A three-player room limit (host + two clients).
- Basic connection status and player-count messages.

**Important:** this is only the networking/lobby foundation. It does not yet synchronize player bodies, movement, inventory, creatures, bases, vehicles, or the world. The first build still needs to be compiled and tested against an actual Subnautica + BepInEx installation.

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
