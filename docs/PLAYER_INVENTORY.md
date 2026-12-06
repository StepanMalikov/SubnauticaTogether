# Player-owned inventory

## Ownership contract

Every participant owns a separate Subnautica inventory. The host is authoritative for shared world objects and validates client intents, but it does not replace a client's local inventory with the host's inventory.

The following data is private to the owning player and must never be broadcast to the room:
- inventory stacks and slot indices;
- quick slots and equipped tools;
- personal storage/container contents;
- player-specific save data.

## Implemented network layer

- `PlayerInventorySnapshot` is a bounded, validated snapshot model (up to 64 stacks, 64 slots, bounded TechType identifiers and stack amounts, no duplicate slot indices).
- The host stores remote snapshots by connected peer ID and sends a snapshot only to that peer.
- A newly connected peer receives only the snapshot associated with its own current peer ID.
- Inventory action packets are client intents. The host receives the sender's peer ID and must validate the requested action against authoritative game state before changing anything.
- World pickup requests contain only a stable world-item network ID; the client cannot choose the TechType or amount it receives.
- The host accepts a pickup only for a currently tracked entity of kind `Item`, reserves the entity against simultaneous pickup requests, broadcasts its despawn, and sends the accepted TechType/count result only to the requesting peer.
- Rejected pickup results contain no item grant.

## Explicit implementation gaps

The network transport is not yet a complete in-game inventory implementation:
- No plugin adapter currently subscribes to inventory-action or world-pickup events and calls the actual Subnautica `Inventory`, `ItemsContainer`, or `Pickupable` APIs.
- The host-side adapter must validate distance, item availability, inventory capacity, stack rules, and the actual TechType/count before completing a pickup.
- The client-side adapter must add a validated grant through the game's normal inventory API and must not add anything for a rejected or timed-out request.
- Drop, move, use, equip, quick-slot, equipment and container operations still need game-side adapters.
- The current snapshot model covers basic stacks only; equipment, quick slots and nested containers are not represented yet.
- Snapshots are held in host memory by transient peer ID. They are not durable across host restarts and do not yet reconnect to a stable player identity after a disconnect.
- Host's own local inventory remains local to the host process; it is not part of remote peer snapshot storage.

## Required live validation

Before describing inventory sync as complete, test with two clients and the host in the target Subnautica build:
1. Each player starts with a distinct inventory.
2. One player picks up a world item; only that player's local inventory changes.
3. All other players see the same world pickup disappear.
4. Two players racing for the same pickup produce exactly one accepted grant.
5. A rejected pickup leaves every inventory unchanged.
6. Drop creates one shared world pickup and removes the item only from its owner.
7. Equipment, quick slots, containers and reconnect persistence are tested separately.

Do not mark the game feature complete based only on network-layer CI. CI verifies packet/model behavior, not Subnautica runtime integration.
