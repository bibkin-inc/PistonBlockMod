# ClassicPiston regression checklist — baseline 1.3.2

The user has already confirmed that all piston variants in 1.3.2 were tested, honey attachment works normally, and picking up a block from a honey chain no longer causes the previous crash. This checklist is retained for future regressions; do not ask the user to repeat the full suite without a reason.

## Core regression scenarios

1. Honey attaches to the ClassicPiston base on the allowed sides.
2. Picking up an ordinary block connected to a ClassicPiston honey chain does not crash.
3. Picking up a block from the middle of a longer honey chain leaves the remaining group in a valid state.
4. Multiple ClassicPistons can be attached and moved as part of a construction.
5. A piston nested inside another moving construction preserves the head's local offset and its own head motion.
6. The original `ClassicPistonBlock` keeps its one-cell stroke and sticky head.
7. `ClassicPistonBlock_2` keeps the non-sticky/no-auto-pull behavior.
8. `ClassicPistonBlock_5` keeps its five-cell continuous Ease-In-Out stroke and sticky behavior.
9. `PistonBlock` and `TriggerPistonBlock` retain their separate activation behavior.

## Edge cases to monitor only if they reappear

- Dense lines of multiple pistons.
- Perpendicular/side-mounted piston arrangements.
- Several nested piston groups being moved or picked up in quick succession.

Do not change `IsMovingSurface`, `IsMobileRootSurface`, the `GetPhysicsModifier`/`GetPhysicsModifiers` split, or `AttachmentGroup` reconstruction solely as cleanup. First record the exact construction and reproduction steps.
