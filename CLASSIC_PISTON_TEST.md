# ClassicPiston test checklist — 1.2.8 test revision

## Existing behavior regression
1. Place the ClassicPiston in all supported orientations. It must appear as one block and not crash.
2. Verify player and projectile activation.
3. Verify the head and rod extend/retract while the base remains fixed during its own stroke.
4. Push the ClassicPiston base with another piston during extension, at full extension, and during retraction. The head must preserve its offset and continue moving relative to the base.
5. Place a normal 1x1 block in front of the retracted head as a cover. The piston must push blocks beyond it and leave pushed blocks at their new positions after retraction.

## Honey chain attachment/release — 1.2.8 focus
6. Place one block in front of the head. Extend so the head catches it. Retract and confirm it follows the head all the way back and is released at the retracted position.
7. Repeat with a block that already has one or more blocks attached to it with honey. The entire honey group must follow the head on extension and return, not just the first block.
8. With the first block caught by the head, add a honey-linked block to its side if the game phase permits. Confirm the new block joins the same moving chain.
9. Add a second/third honey link and verify the chain moves as one group.
10. After retraction, verify the payload's internal honey links remain intact, while the payload is no longer attached to the piston base.
11. Repeat tests 6–10 with the permanent 1x1 cover. It and its own honey-connected pieces should remain with the head and continue to push rather than pull.
12. Test payloads with Rigidbody2D components and blocks that were already parented to another Placeable before capture.
13. While the head is holding a payload at full extension, attach another ordinary block to the captured block with honey. Confirm the new block joins the head's movement and is released with the payload after retraction.
14. Repeat with a two- or three-link chain added after the first block has already been captured. Confirm no link remains behind at the piston base.
15. Push a pre-existing honey group with the head. Confirm every member moves exactly once, including members nested under another Placeable.
16. Verify piston-side honey attachments (on the three button sides) remain with the base when a temporary head payload is released.

## Portability/build
17. Build on another machine by setting UCH_GAME_DIR and BEPINEX_DIR, or passing -p:GameDir and -p:BepInExDir.
18. Confirm build does not copy into any profile unless -p:DeployToProfile=true is supplied.

## Future, not implemented in 1.2.8
- Add a separate ClassicPiston variant with a 5-block stroke. Keep the current one-block ClassicPiston unchanged.


## `ClassicPistonBlock_2` diagnostic tests

19. Confirm both `ClassicPistonBlock` and `ClassicPistonBlock_2` appear in the block list; the original block must retain its built-in sticky behavior.
20. Place `ClassicPistonBlock_2`, put a vanilla 1x1 block immediately in front of its retracted head, and attach one more block to that 1x1 block with honey before activating the piston.
21. Add a third block to the same honey group and repeat. Confirm the piston pushes the whole pre-built honey group forward and leaves it in place when the head retracts.
22. Compare with the original `ClassicPistonBlock`: it should still automatically capture/pull the block in front of its head.

Note: the moving head itself is not a vanilla `Placeable`, so vanilla honey cannot be placed directly on the head. In this diagnostic variant, use the ordinary 1x1 block as the honey attachment surface.
