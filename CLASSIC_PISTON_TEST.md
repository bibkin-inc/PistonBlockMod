# ClassicPiston test checklist — 1.3.0

## First-use detection and physics initialization
1. Start a map with several ClassicPistons placed in a row. Do not activate any of them during setup. Enter PLAY and test the first piston interaction immediately.
2. Repeat with pistons placed side-by-side and at right angles. The first overlap/push should detect neighboring blocks and piston heads without having to press every piston once beforehand.
3. Repeat after rotating pistons into each supported orientation.
4. Compare with the old workaround: manually press each piston once. The new build should not need this priming step.

## Existing one-cell behavior regression
5. Place `ClassicPistonBlock` in all supported orientations. It must appear as one block and not crash.
6. Verify player and projectile activation.
7. Verify the head and rod extend/retract while the base remains fixed during its own stroke.
8. Push the ClassicPiston base with another piston during extension, at full extension, and during retraction. The head must preserve its offset and continue moving relative to the base.
9. Place a normal 1x1 block in front of the retracted head as a cover. The piston must push blocks beyond it and leave pushed blocks at their new positions after retraction.

## Honey chain attachment/release
10. Place one block in front of the head. Extend so the head catches it. Retract and confirm it follows the head all the way back and is released at the retracted position.
11. Repeat with a block that already has one or more blocks attached to it with honey. The entire honey group must follow the head on extension and return.
12. With the first block caught by the head, add a honey-linked block to its side if the game phase permits. Confirm the new block joins the same moving chain.
13. Add a second/third honey link and verify the chain moves as one group.
14. After retraction, verify the payload's internal honey links remain intact, while the payload is no longer attached to the piston base.
15. Repeat with the permanent 1x1 cover. It and its own honey-connected pieces should remain with the head and continue to push rather than pull.
16. Push a pre-existing honey group with the head. Confirm every member moves exactly once, including members nested under another Placeable.
17. Verify piston-side honey attachments (on the three button sides) remain with the base when a temporary head payload is released.

## `ClassicPistonBlock_2` diagnostic tests
18. Confirm `ClassicPistonBlock_2` still appears and remains non-sticky.
19. Put a vanilla 1x1 block immediately in front of its retracted head, attach more blocks to that block with honey, and verify the pre-built group is pushed together.

## `ClassicPistonBlock_5` five-cell tests
20. Confirm `ClassicPistonBlock_5` appears as a separate block and the original `ClassicPistonBlock` still travels exactly one cell.
21. Test the five-cell piston in all four orientations. The head must travel five cells continuously, not stop at intermediate cell boundaries.
22. Observe the start, middle and end of travel: it should accelerate smoothly, move fastest around the middle, and slow smoothly near the end.
23. Test a single block in front of the head, a honey-linked chain, and a 1x1 cover with further blocks beyond it.
24. Confirm the five-cell piston pushes blocks throughout the complete stroke and the sticky head returns the captured payload correctly.
25. Push the five-cell piston base with another piston while its head is extending and retracting. Base and head movement must remain relative and simultaneous.
26. Place two or more five-cell/one-cell pistons in rows and perpendicular arrangements. Check for interference, wrong block detection, duplicate pushes, and missed first activations.

## Build/deployment
27. Confirm `PistonBlockMod.csproj` contains `<DeployToProfile>true</DeployToProfile>`.
28. Build with the intended `BepInExDir` and verify the resulting DLL is copied to that profile's `BepInEx/plugins` folder.
29. Confirm the BepInEx log reports plugin version `1.3.0` and registers `ClassicPistonBlock_5`.
