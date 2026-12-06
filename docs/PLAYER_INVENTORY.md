# Player-owned inventory

## Ownership contract

Every participant owns a separate Subnautica inventory. The host is authoritative for shared world objects and validates client intents, but it does not replace a client's local inventory with the host's inventory.

The following data is private to the owning player and must never be broadcast to the room:
- inventory stacks and slot indices;
- quick slots and equipped tools;
- personal storage/container contents;
- player-specific save data.

## Implemented game and network adapters

- `PlayerInventorySnapshot` is bounded and validates up to 64 entries, unique slot indices, TechType identifiers, amounts, per-item width/height, and the main-grid capacity (1–64 cells).
- Each main-grid entry includes its actual `InventoryItem.width/height`; host capacity accounting counts occupied cells (area), not just the number of item objects.
- Harmony postfixes observe Subnautica's real `Inventory.OnAddItem/OnRemoveItem/OnEquip/OnUnequip`, `ItemsContainer.NotifyAddItem/NotifyRemoveItem`, and `Equipment.NotifyEquip/NotifyUnequip` methods.
- After a short debounce, the client enumerates its own main inventory and equipment through the game's `Inventory.Get()`, `ItemsContainer`, and `Equipment` APIs, then sends a private snapshot to the host.
- The host keeps client-reported snapshots separate from host-published snapshots. Client inventories are keyed by connected peer ID and are never broadcast to the other players.
- The host uses reported main-grid capacity and item footprints to reject a pickup when no cell is available, and reserves capacity while accepted pickups are awaiting a fresh snapshot.
- The network layer rejects remote inventory action intents unless the sender's latest private snapshot contains the requested source slot with the same TechType and enough reported quantity; Drop/Use/Pickup require no target slot, while Move requires a different valid target slot. This is input validation only, not yet an authoritative game-side move/drop executor.
- The plugin intercepts client `Pickupable.OnHandClick`. The client checks `AllowedToPickUp`, identifies the matching host-tracked item by TechType and position, and sends only its network ID.
- The host validates that the tracked item still exists, remains pickupable and unattached, matches the recorded TechType, is within 5 metres of the requesting player's fresh network position, and that the owner's latest snapshot has room.
- Duplicate or stale pickup requests receive an explicit rejection; a second player racing for an already-claimed item cannot receive a second grant.
- Clients suppress duplicate clicks while a request is pending. An approved claim remains locked until the reliable commit acknowledgement or peer disconnect; this avoids releasing a world item after the client may already have added it locally.
- On approval, the host reserves the world item and the requesting player's reported inventory capacity without despawning it. The client invokes the game's original `OnHandClick` locally and checks the native `attached` state. Only after a successful client acknowledgement does the host remove the world item and broadcast its despawn. A failed native pickup cancels the claim and releases the reservation.
- Other clients remove their matching world-item replica after receiving the host's despawn. When an item is not loaded in a client's scene, the plugin asynchronously loads the matching TechType prefab through `CraftData.GetPrefabForTechTypeAsync` and creates a local Pickupable replica.
- The accepted item grant is sent only to the requesting peer. If another player wins a simultaneous pickup, the losing client's pending replica is cleaned up when the rejection/despawn sequence completes.

## Explicit implementation gaps

This is a first working integration layer, not a finished inventory system:
- The owner snapshot is a client report used for capacity checks; the host does not yet simulate every inventory transaction or restore the snapshot into a new local save.
- Capacity validation accounts for the footprint area of reported main-grid items, but does not yet reproduce all placement, container-specific, stack, or equipment-only pickup rules.
- The plugin hooks the native `Pickupable.Drop` method (three-argument overload) after the game's own drop operation. Clients send the resulting TechType and world transform to the host; the host rejects stale/duplicate requests, checks the reported owner inventory and player proximity, consumes one reported item, creates the authoritative prefab, and publishes its world entity state. The dropping client reuses its already-dropped local object when the host state arrives.
- Move, use, quick-slot binding/selection, held-tool model synchronization, and nested storage operations still need game-side adapters.
- Prefab creation and pickup-replica reconciliation are compiled but still require live validation in the target Subnautica build. The host can only scan world objects currently loaded in its own scene around connected player positions.
- The host stores snapshots by transient peer ID only. They are not durable across host restarts and do not reconnect to a stable player identity after disconnect.
- Host's own local inventory remains local to the host process; it is not part of remote peer snapshot storage.

## Required live validation

Before describing inventory sync as complete, test with two clients and the host in the target Subnautica build:
1. Each player starts with a distinct inventory.
2. One player picks up a world item; only that player's local inventory changes, and the host despawns it only after the native pickup acknowledgement.
3. All other players see the same world pickup disappear.
4. Two players racing for the same pickup produce exactly one accepted grant; the second request is rejected while the first claim is reserved.
5. A rejected pickup leaves every inventory unchanged.
6. Drop creates one shared world pickup and removes the item only from its owner.
7. Equipment, quick slots, containers and reconnect persistence are tested separately.

Do not mark the game feature complete based only on network-layer CI. CI verifies packet/model behavior, not Subnautica runtime integration.
