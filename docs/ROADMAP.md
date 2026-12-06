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
- [x] Estimate and relay player velocity
- [x] Replace capsule creation with an attempt to clone the original player body hierarchy
- [x] Feed basic locomotion speed/axis floats into remote Animator
- [x] Capture bounded Float/Int/Bool parameters from the local body Animator hierarchy
- [x] Relay remote Animator parameters through the host and replay current states to late joiners
- [x] Relay one-shot Animator SetTrigger events reliably through the host (not replayed to late joiners)
- [x] Buffer early animation snapshots/triggers until the first remote pose creates that player's avatar
- [x] Keep the remote body under a separate replicated player root while preserving its local offset/rotation
- [x] Disable copied body gameplay scripts and colliders; freeze cloned rigidbodies
- [x] Remove remote avatars on peer departure and clear visuals when host connection is lost
- [x] Test disconnect notifications in host/client smoke test
- [ ] Verify body clone hierarchy and visible model in a live two-client game
- [ ] Synchronize underwater/swim state, aiming and held-tool visuals (one-shot Animator triggers are now relayed)

## Milestone 0.3 - shared map and creature sightings
- [x] Versioned-in-code packet types for beacon marker reports and world snapshots
- [x] Client beacon sightings are relayed through the host
- [x] Host assigns stable network IDs to nearby loaded creatures
- [x] Host publishes creature spawn/state/despawn lifecycle updates
- [x] Late joiners receive current tracked creature states
- [x] Shared map consumes host-authoritative creature states
- [x] Shared local radar window for beacons and creature sightings
- [ ] Verify Beacon and Creature reflection discovery against the target game build
- [ ] Replace creature map markers with real game creature instances and host-authoritative AI

## Milestone 0.4 - authoritative entity transport
- [x] Stable network entity IDs and typed entity states
- [x] Spawn/state/despawn message model with sequence numbers
- [x] Host-authoritative entity state publication
- [x] Client interaction requests (host must validate before applying)
- [x] Late-join snapshot replay for tracked entities
- [x] Initial player body clone and basic locomotion Animator adapter (runtime verification pending)
- [ ] Verify the complete player model and Animator adapter in a live game (typed parameter transport is implemented)
- [ ] Game-side creature AI and lifecycle adapter
- [ ] Verify spawn/despawn/state reconciliation in a live game session

## Milestone 0.5 - shared world
- [x] Host-side creature and pickupable tracking around the host and fresh remote-player positions (only objects currently loaded in the host's game scene)
- [x] Add bounded private per-peer inventory snapshot transport and inventory-action intent packets
- [x] Add host-validated world-item pickup request/result transport with owner-only grant delivery
- [x] Discover the target build's Pickupable.OnHandClick, GetTechName, GetTechType and AllowedToPickUp API from its runtime diagnostic log
- [x] Host scans real Pickupable components and assigns stable network IDs by host-side Unity instance identity
- [x] Clients intercept world-item clicks, ask the host to validate item identity and a 5 m range, then invoke the native pickup handler only after approval
- [x] Client confirms native inventory attachment before the host despawns the authoritative world item
- [x] Host reserves item and inventory capacity during approval, rejects competing pickup requests, and releases reservations on client failure or disconnect
- [x] Host removes the world item and broadcasts its despawn only after receiving the client's successful native-pickup acknowledgement; item markers are included in the shared map
- [x] Other clients remove the matching local world-item replica after the host-authoritative despawn
- [x] Add best-effort TechType prefab loading for missing remote item replicas, with a visible marker fallback while loading or when the prefab API is unavailable
- [ ] Verify native item prefab loading, pickup collision/physics and cleanup in a live two-client game
- [ ] Verify approved pickup, inventory-full rejection, item-footprint edge cases and duplicate-click races in a live two-client game
- [x] Hook Inventory / ItemsContainer / Equipment mutation events and send bounded owner-only inventory snapshots to the host
- [x] Report main-grid capacity and per-item width/height; host rejects pickups when reported occupied-cell area leaves no room
- [x] Suppress duplicate pending pickup clicks; retain approved claims until reliable commit acknowledgement or peer disconnect to avoid duplicate items after a timeout
- [ ] Synchronize equipment, quick-slot binding/selection, containers, item drop/use/move and complete stack rules
- [ ] Persist private inventory snapshots against stable player identities across disconnects/restarts
- [ ] Shared construction and base modules
- [ ] Seamoth, Prawn Suit and Cyclops synchronization
- [ ] Shared save lifecycle
- [ ] Story, time, weather, resources and persistence

See [ENTITY_REPLICATION.md](ENTITY_REPLICATION.md) for the protocol contract and explicit implementation gaps. See [PLAYER_INVENTORY.md](PLAYER_INVENTORY.md) for the private inventory ownership model, implemented transport and remaining game-side work.

## Networking rules
- The host is authoritative for tracked nearby creature lifecycle states and shared beacon sightings; creature AI is not synchronized yet.
- The room has at most three total players.
- All network messages are bounded and validated before use.
- Direct IP/UDP is the first transport; NAT traversal and public matchmaking are later work.
