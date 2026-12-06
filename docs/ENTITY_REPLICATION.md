# Entity replication architecture

This document defines the next multiplayer layer for Subnautica Together. It is an implementation contract, not a claim that all game systems are already synchronized.

## Authority model

- The host owns the authoritative world state.
- Clients send interaction requests, never authoritative world mutations.
- The host validates each request against the current entity, distance, permissions, cooldowns and game rules.
- The host publishes resulting entity lifecycle/state messages.
- A joining client receives a snapshot of all currently tracked entities.
- Every entity has a stable network ID. Unity instance IDs are process-local and must never be used as network identity.

## Replicated entity envelope

`ReplicatedEntityState` contains:
- Stable `NetworkId` and entity kind
- Spawn, state-update or despawn operation
- Monotonic per-entity sequence number
- Position, rotation (Euler representation for the first protocol version), velocity
- Animation state ID and bit flags
- Bounded game-specific payload (maximum 256 characters)

Spawn/despawn messages use reliable ordered delivery. Frequent state updates use sequenced delivery so stale movement packets do not build up.

## Interaction requests

Clients send `EntityInteractionRequest` with an entity ID, action ID and bounded payload. The host raises `EntityInteractionRequested`; a game-specific adapter must validate and execute it. The network layer deliberately does not trust a client to declare that an item was picked up, a creature died, a base piece was built or a vehicle moved.

## Game adapters still required

The transport is generic. The creature tracker now covers identity and lifecycle for nearby objects found in the host's loaded world, but does not instantiate real remote creatures. The following adapters are not implemented yet and must be built and verified against the actual Subnautica assemblies:

1. Player avatar adapter: finish the current body-clone and basic locomotion-speed prototype; then replicate underwater/swim state, aiming, tool use, damage, equipment visuals and vehicle/subroot attachment.
2. Creature adapter: stable creature identity and basic host-published spawn/state/despawn are now wired for creatures discovered by the host's local scan. Still required: actual remote creature spawning, host-owned AI, target/state transitions, health, damage, death, loot and respawn.
3. Item adapter: world pickup/drop, inventory/container contents, crafting and item ownership.
4. Construction adapter: base pieces, modules, power, hull integrity, doors, furniture and deconstruction.
5. Vehicle adapter: pilot state, movement, health, upgrades, storage, energy and interaction animations.
6. World/story adapter: resources, plants, time, weather, story events and persistent world changes.

## Compatibility and references

Nitrox is an open-source reference for entity lifecycle, asynchronous world spawning, persistence, building, vehicles and multiplayer UI. Its repository is GPL-3.0; this project does not copy its source files. Any future code reuse must comply with that license and retain all required notices.

Nautilus is the supported modding library for the post-2025 Subnautica build. BepInEx/Harmony remains the patching/loading layer. A concrete adapter should be compiled against the user's actual game assemblies before it is shipped.

## Current implementation status

Implemented in the network assembly:
- Validated entity state model and bounded payload
- Host-authoritative entity state publication
- Reliable lifecycle delivery and sequenced state delivery
- Client interaction request transport
- Host-side entity snapshot replay to late joiners
- `WorldEntityTracker` maps host-local Unity instance IDs to stable session network IDs and emits sequenced spawn/state/despawn lifecycle states
- Plugin scans nearby loaded host creatures and publishes lifecycle states; clients consume these states for shared radar markers
- Network smoke tests verify stable ID reuse, monotonic state sequences and despawn after a complete scan
- Network smoke-test coverage for spawn-state delivery, interaction requests and player velocity relay
- Player pose packets now include estimated velocity; remote Animator receives `move_speed` and `move_speed_x/y/z` values
- Incoming player pose packets reject NaN/infinite values, implausibly large world coordinates/angles, and speeds above 50 game units per second before relaying
- Cloned remote body disables colliders, makes rigidbodies kinematic, and disables copied MonoBehaviours except Animator to avoid local-player scripts controlling the remote visual
- Host removes a departed peer's avatar; clients clear session visuals and report loss of host connection

Not implemented:
- Runtime-verified creation and lifecycle of original Subnautica player models
- Verify copied player-body scripts and physics behavior against the actual game
- Full Animator/controller replication (only basic locomotion speed/axis floats are currently driven from estimated velocity)
- Actual creature AI/state synchronization, remote creature object spawning, and simulation outside the host's currently loaded area
- Inventory, building, vehicle, save or story synchronization
- Runtime verification inside Subnautica

Do not describe the generic network envelope as full multiplayer synchronization until the game adapters above exist and are tested in a live two-client session.
