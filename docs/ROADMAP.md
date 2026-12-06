# Development roadmap

The project is an independent multiplayer implementation. It does not use Nitrox code.

## Milestone 0.1 - lobby transport
- [x] BepInEx plugin entry point
- [x] In-game debug lobby window
- [x] Host a UDP lobby
- [x] Connect clients by host IP
- [x] Enforce a maximum of three players (host + two clients)
- [x] Compile the platform-independent network assembly in GitHub Actions
- [x] Run a local host-client smoke test for room handshake and bidirectional pose relay
- [ ] Verify full plugin compilation against the target Subnautica/BepInEx installation
- [ ] Test two clients joining and leaving

## Milestone 0.2 - player presence
- [x] Assign room-local peer IDs for connected clients
- [ ] Exchange player names and protocol versions
- [x] Spawn temporary remote player capsule representations
- [x] Synchronize position and yaw through the host at 10 updates per second
- [ ] Replace debug capsules with actual Subnautica player models and animation

## Milestone 0.3 - world state
- [ ] Define authoritative host state
- [ ] Synchronize interactable objects and inventory changes
- [ ] Handle late join and reconnect

## Milestone 0.4 - gameplay
- [ ] Shared construction
- [ ] Creature state synchronization
- [ ] Seamoth, Prawn Suit and Cyclops synchronization

## Networking rules
- The host is player one.
- The room has at most three total players.
- The host is authoritative for shared world state.
- All network messages must be versioned and validated.
- The first prototype uses direct IP/UDP. Internet matchmaking and NAT traversal are later work.
