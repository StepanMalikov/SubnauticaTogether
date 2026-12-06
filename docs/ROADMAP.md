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

## Milestone 0.4 - authoritative entity transport
- [x] Stable network entity IDs and typed entity states
- [x] Spawn/state/despawn message model with sequence numbers
- [x] Host-authoritative entity state publication
- [x] Client interaction requests (host must validate before applying)
- [x] Late-join snapshot replay for tracked entities
- [ ] Game-side player model and Animator adapter
- [ ] Game-side creature AI and lifecycle adapter
- [ ] Verify spawn/despawn/state reconciliation in a live game session

## Milestone 0.5 - shared world
- [ ] Synchronize inventory and interactable object state
- [ ] Shared construction and base modules
- [ ] Seamoth, Prawn Suit and Cyclops synchronization
- [ ] Shared save lifecycle
- [ ] Story, time, weather, resources and persistence

See [ENTITY_REPLICATION.md](ENTITY_REPLICATION.md) for the protocol contract and explicit implementation gaps.

## Networking rules
- The host is authoritative for creature sightings and shared marker snapshots.
- The room has at most three total players.
- All network messages are bounded and validated before use.
- Direct IP/UDP is the first transport; NAT traversal and public matchmaking are later work.
