# Classic piston test checklist — 1.2.4

The ClassicPiston base is the only independently placed/saved game piece. Its moving head and rod are ordinary child GameObjects. The head has a SpriteRenderer, BoxCollider2D and its own kinematic Rigidbody2D, but no Placeable component, PlaceableMetadata, network ID or independent save entry.

## Basic behavior
1. Confirm the ClassicPiston appears once in the inventory and on the placement cursor.
2. Place it on the map. There must be no second item or second Placeable lifecycle.
3. Trigger it in all four orientations and confirm only the head/rod move while the base remains fixed during its own stroke.
4. Stand on the head while it moves and check that platform motion is inherited.
5. Put a normal 1x1 block against the retracted head. It should stay attached to the head as a cover; the head should push the next blocks without pulling them back on retraction.
6. With no cover, let the head reach a block at full extension. The block should be pulled back by the sticky head and released when the head retracts.
7. Test pushing multiple adjacent blocks and a fixed set piece.
8. Test player and projectile activation, including the hockey puck.
9. Pause with Escape during extension and retraction, then resume.
10. Pick up and replace the piston with a permanent 1x1 cover already attached; the cover should remain aligned with the head.
11. Save, leave and reload a level containing the ClassicPiston and any blocks attached to its head.

## New 1.2.4 regression tests — moving base and moving head at the same time
12. Start extending the ClassicPiston, then push its base with a second piston before the head reaches full extension. The head should continue its stroke relative to the moving base; it must not travel toward its original world-space position.
13. Fully extend the ClassicPiston, then push the base with another piston. The head, rod and any attached blocks must move with the base, preserving their relative offsets.
14. Start retracting, then push the base before the head reaches its retracted position. Retraction should continue relative to the new base position.
15. Repeat tests 12–14 with the ClassicPiston rotated in each supported orientation.
16. Repeat tests 12–14 with a permanent 1x1 cap and with a temporarily attached sticky payload. The payload must remain aligned with the head.
17. While another piston pushes the ClassicPiston and its head is moving, stand on the head and verify that the combined movement is inherited without unexpected sliding or a duplicated push.
18. Make two pistons push each other and verify they do not split apart or return the head to an earlier position. Also note any collision penetration or jitter.

No DLL is included. Build the source with the same game/BepInEx references used by the project. This revision has not been compiled or tested in-game in the current environment; the checklist above is required before treating the fix as confirmed.
