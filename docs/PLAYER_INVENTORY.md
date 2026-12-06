# Player-owned inventory design

## Requirement

Each connected player keeps a completely private Subnautica inventory. A player's item slots, quick slots, equipment, storage contents and local save data must never be copied into another player's inventory.

## Important distinction

The current prototype does not contain an inventory replication adapter. Each running Subnautica process owns its own `Inventory.main` and local save state, so the existing network layer does not currently merge or overwrite player inventories. Do not add a host-wide inventory snapshot or broadcast inventory contents to every peer.

The missing multiplayer behavior is world-item ownership: without a host-authoritative pickup/drop adapter, two players may still observe or attempt to collect the same world pickup independently. Solving that must not make their inventories shared.

## Authority and data flow

1. The local game remains responsible for rendering and storing that player's inventory, equipment, quick slots and containers.
2. A client sends a pickup request containing only the stable network ID of the world pickup. It must not tell the host what item or quantity to grant.
3. The host resolves the network ID to its own loaded `Pickupable` object, checks that the item still exists and validates distance and game rules.
4. If accepted, the host claims/despawns the world pickup exactly once and sends the pickup result only to the requesting peer. Other peers receive only the world-entity despawn.
5. The requesting client adds the host-validated item to its own local `Inventory.main`. No inventory contents are sent to other peers.
6. A drop is the inverse: the owner asks the host to create/claim a world pickup; the host broadcasts that world entity, while the dropping player's local inventory removes the item through the normal game API.
7. Crafting, equipment and container interactions must follow the same ownership boundary. A personal container is private unless a later explicit shared-storage feature is designed.

## Reconnect and saves

Inventory persistence stays in the player's own Subnautica save. A reconnect must not load the host's inventory into the client. The network layer may later persist world pickup claims, but it must not persist or restore private inventory snapshots.

## Security and consistency rules

- Host validates every pickup/drop request against its authoritative world state.
- A world pickup can be claimed at most once.
- Clients never submit authoritative TechType/count values for a grant.
- Inventory contents are never broadcast to the room.
- A grant is sent only to the requesting peer after host acceptance.
- Late-join snapshots contain world entities, not private player inventories.
- Failed or rejected pickup requests leave the local inventory unchanged.
- Disconnecting a player does not transfer their inventory to the host or another player.

## Implementation status

This document records the intended ownership contract. The current code has generic entity interaction transport, but no real `Pickupable` / `Inventory` game adapter yet. The next implementation step is to verify the target game's pickup and inventory method signatures against the user's installed `Assembly-CSharp.dll`, then add the host-side item claim and owner-only grant path with tests. Do not mark inventory synchronization complete until a live two-client test proves that one player can collect an item, the other sees the world pickup disappear, and only the collector receives it in their inventory.
