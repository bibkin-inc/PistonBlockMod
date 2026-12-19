# Classic piston test checklist — 1.2.2

The ClassicPiston base is the only independently placed/saved game piece.
Its moving head and rod are ordinary child GameObjects. The head has a
SpriteRenderer, BoxCollider2D and its own kinematic Rigidbody2D, but no
Placeable component, PlaceableMetadata, network ID or independent save entry.

Test in game:
1. Confirm the ClassicPiston appears once in the inventory and on the placement cursor.
2. Place it on the map. There must be no second item or second Placeable lifecycle.
3. Trigger it in all four orientations and confirm only the head/rod move while the base remains fixed.
4. Stand on the head while it moves and check that platform motion is inherited.
5. Put a normal 1x1 block against the retracted head. It should stay attached to the head as a cover; the head should push the next blocks without pulling them back on retraction.
6. With no cover, let the head reach a block at full extension. The block should be pulled back by the sticky head and released when the head retracts.
7. Test pushing multiple adjacent blocks and a fixed set piece.
8. Test player and projectile activation, including the hockey puck.
9. Pause with Escape during extension and retraction, then resume.
10. Pick up and replace the piston with a permanent 1x1 cover already attached; the cover should remain aligned with the head.
11. Save, leave and reload a level containing the ClassicPiston and any blocks attached to its head.

No DLL is included. Build the source with the same game/BepInEx references used by the project.
