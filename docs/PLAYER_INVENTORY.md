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
- Client-reported snapshots are stored separately from host-published private snapshots, keyed by connected peer ID; a newly connected peer receives only its own host-published snapshot.
- Inventory action packets are client intents. The host receives the sender's peer ID; game-side validation and application for move/drop/use/equip remain unfinished.
- The plugin scans actual `Pickupable` components on the host, reads their `GetTechName` / `GetTechType` values and assigns stable host network IDs.
- The plugin intercepts client `Pickupable.OnHandClick`: the client checks `AllowedToPickUp`, identifies the matching host-tracked item by TechType and position, and sends only its network ID.
- The host checks that the tracked Pickupable still exists, remains pickupable, matches the recorded TechType and is within 5 metres of the requesting player's last network position.
- On approval, the host removes the world item and broadcasts its despawn; the requesting client invokes the game's original `OnHandClick` locally so the normal Subnautica inventory path grants the item to that player only.
- Other clients remove their matching local world-item replica after receiving the host's despawn. The accepted TechType/count result is sent only to the requesting peer; rejected results contain no item grant.

## Explicit implementation gaps

The pickup path is now wired to the target build's `Pickupable` API, but it is not yet live-game verified:
- The client performs the game's `AllowedToPickUp` check before requesting approval; inventory-full and race conditions still need validation in a real two-client session.
- The host validates item identity, availability, TechType and a 5 m distance using the latest relayed player position. It does not yet have a complete server-side mirror of each remote player's inventory capacity.
- The requesting client invokes the native `OnHandClick` only after host approval; this preserves the game's own item/inventory behavior, but the result still needs live testing for full inventory, failed pickup and disconnect timing.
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
