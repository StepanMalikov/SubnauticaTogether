# Subnautica Together

An independent multiplayer mod prototype for the original Subnautica. The target is **up to 3 players total** (one host and two clients).

This project is being developed from scratch and does not use Nitrox source code. Its networking layer does not depend on Steamworks or Epic Online Services, with a goal of supporting Steam, Epic Games, and standalone installations. Compatibility with every game build has not yet been verified; see [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Current status: 0.1.6 - selectable host network interface

The first milestone adds:
- A BepInEx plugin entry point.
- A small in-game lobby panel, with a configurable F6 hotkey and a persistent mouse-accessible show/hide control.
- Detect active local IPv4 adapters, including Radmin VPN when its adapter is active.
- Select the local IPv4 address to host on; the UDP listener binds to that exact interface and displays the selected address.
- Host a room on UDP port `27015`.
- Join a host by IP address and an 8-character room code.
- A three-player room limit (host + two clients).
- Basic connection status and player-count messages.
- A generated room code to keep random players from joining a hosted lobby.
- Basic remote position and yaw relay at 10 updates per second.
- Temporary capsule representations for other players, with smoothing.

**Important:** this is an early multiplayer prototype. It relays basic player position and yaw and displays debug capsules, but it does not yet use the real player model/animations or synchronize inventory, creatures, bases, vehicles, or shared world state. The standalone network assembly builds and passes a local host-client pose relay smoke test in GitHub Actions. The F6 shortcut now uses BepInEx's KeyboardShortcut input abstraction, and the panel has a persistent mouse-accessible fallback button. The BepInEx plugin still needs a local build and in-game verification against an actual Subnautica installation.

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

For Radmin VPN, both players must be in the same Radmin network. The host selects the address marked [Radmin] and shares that exact address and the room code. A normal LAN adapter address is only useful to players who can reach that LAN. The first prototype uses direct IP/UDP. Internet matchmaking and NAT traversal are not part of this milestone.
