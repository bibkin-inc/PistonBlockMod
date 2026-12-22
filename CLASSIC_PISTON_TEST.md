# Classic piston test checklist — 1.2.5

The ClassicPiston base is the only independently placed/saved game piece. Its moving head and rod are child GameObjects. The head has a SpriteRenderer, BoxCollider2D and a kinematic Rigidbody2D, but no Placeable component or independent save entry. The invisible shaft bridge is a child BoxCollider2D, not a Placeable.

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

## 1.2.4 coordinate regression tests
12. Start extending the ClassicPiston, then push its base with a second piston before the head reaches full extension. The head should continue its stroke relative to the moving base; it must not travel toward its original world-space position.
13. Fully extend the ClassicPiston, then push the base with another piston. The head, rod and any attached blocks must move with the base, preserving their relative offsets.
14. Start retracting, then push the base before the head reaches its retracted position. Retraction should continue relative to the new base position.
15. Repeat tests 12–14 with the ClassicPiston rotated in each supported orientation.

## 1.2.5 honey-chain tests
16. Let the ClassicPiston capture one block and come to a stop. Then place/attach a second block using honey to the captured block. Confirm the second block actually joins the honey attachment group rather than merely being pushed on contact.
17. Activate retraction. The full honey-connected chain should follow the head while it returns, not leave the second block behind.
18. Repeat with three or more blocks in a chain.
19. Repeat with an existing honey chain already connected before the head captures the first block.
20. Test permanent 1x1 cap and temporary sticky payload separately; the cap should remain with the head while temporary payload should release at the end of return, preserving its own honey links.

## 1.2.5 shaft-gap tests
21. Rotate the ClassicPiston horizontally and fully extend it. Walk over the gap between base and head from both directions. The player must not fall into the gap or become trapped there.
22. Repeat tests 21 with the other three orientations.
23. Confirm the invisible shaft bridge is absent when fully retracted and does not visually render.
24. Push placed blocks near/along the shaft and confirm the bridge does not block them or become part of the honey/pushing payload.
25. Verify the player can stand and move naturally across the bridge without being launched or snagged.

## Combined movement tests
26. While another piston pushes the ClassicPiston and its head is moving, stand on the head and verify the combined movement is inherited without unexpected sliding or a duplicated push.
27. Make two pistons push each other and verify they do not split apart or return the head to an earlier position. Also note any collision penetration or jitter.

No DLL is included. Build the source with the same game/BepInEx references used by the project. This revision has not been compiled or tested in-game in the current environment; the checklist above is required before treating the fixes as confirmed.
