# Development roadmap

The project is an independent multiplayer implementation. It does not use Nitrox code.

## Milestone 0.1 - lobby transport
- [x] BepInEx plugin entry point
- [x] Host a UDP lobby
- [x] Connect clients by host IP and room code
- [x] Three-player limit
- [x] Local host-client smoke test for handshake and player pose relay

## Milestone 0.2 - player presence
- [x] Player position/yaw relay
- [x] Temporary remote player capsule representations
- [ ] Replace debug capsules with actual player models and animation

## Milestone 0.3 - shared map and creature sightings
- [x] Versioned-in-code packet types for beacon marker reports and world snapshots
- [x] Client beacon and creature sightings are relayed through the host
- [x] Host publishes nearby creature position sightings
- [x] Shared local radar window for beacons and creature sightings
- [ ] Verify Beacon and Creature reflection discovery against the target game build
- [ ] Replace visual proxies with real replicated game objects

## Milestone 0.4 - authoritative creature simulation
- [ ] Synchronize creature identity and spawn/despawn lifecycle
- [ ] Synchronize AI state, target selection, health, damage, death, and loot
- [ ] Avoid duplicate local AI and reconcile host-authoritative entities
- [ ] Add late-join snapshot and reconnect recovery

## Milestone 0.5 - shared world
- [ ] Synchronize inventory and interactable object state
- [ ] Shared construction and base modules
- [ ] Seamoth, Prawn Suit and Cyclops synchronization
- [ ] Shared save lifecycle

## Networking rules
- The host is authoritative for creature sightings and shared marker snapshots.
- The room has at most three total players.
- All network messages are bounded and validated before use.
- Direct IP/UDP is the first transport; NAT traversal and public matchmaking are later work.
