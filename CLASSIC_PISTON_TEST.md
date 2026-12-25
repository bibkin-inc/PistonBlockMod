# ClassicPiston test checklist — 1.3.4

## Confirmed 1.3.2 baseline (do not re-test unless regression appears)
- User confirmed normal honey attachment works.
- User confirmed picking up blocks from honey chains no longer crashes.
- The ordinary one-cell ClassicPiston is considered working.

## New 1.3.4 tests — long piston pulling another piston back
1. Place a `ClassicPistonBlock_5` facing a separate `ClassicPistonBlock`. Activate it and confirm the target piston moves forward during the five-cell stroke and returns with the head.
2. Repeat with another `ClassicPistonBlock_5` as the target.
3. Repeat with the target piston connected to one or more blocks by honey. Confirm the target piston and all its own attached pieces return together.
4. Repeat with the target piston's own head partly or fully extended. Its head offset must remain relative to its own base while the whole piston is carried.
5. Repeat at least five times in the same arrangement to catch intermittent return failures.
6. After release, activate the target piston and confirm its own head still moves normally.
7. After release, add/remove honey and pick up a block from the target group. Confirm the target group's own AttachmentGroup remains valid.
8. Test a target piston that starts directly in front of the long piston and another that is several cells away, so both initial-cover capture and end-of-stroke capture are exercised.
9. If a failure occurs, note whether the target piston: (a) was never caught, (b) moved with the head but detached early, or (c) returned but was released at the wrong position.

## Regression guard
10. Confirm the ordinary `ClassicPistonBlock` still follows the 1.3.2 behavior and does not use independent mobile-group carry.
11. Confirm `ClassicPistonBlock_2`, `PistonBlock`, and `TriggerPistonBlock` still load and behave as before.
12. Confirm the target piston remains independently mobile and its controller still works after it has been carried and released.

## Build/deployment
13. Confirm `PistonBlockMod.csproj` contains `<DeployToProfile>true</DeployToProfile>`.
14. Build with `BepInExDir` set to the intended r2modman profile and confirm the DLL is copied into that profile's `BepInEx/plugins` folder.
15. Confirm BepInEx reports plugin version `1.3.4`.


## 1.3.4 — five-cell mobile-piston carry regression tests

1. Place a `ClassicPistonBlock_5` facing another `ClassicPistonBlock` with no gap. Extend and retract. The target piston should return with the long head.
2. Repeat with the target piston placed 2, 3, and 4 cells in front so contact occurs during the stroke rather than at its initial/final position.
3. Attach one or more ordinary blocks to the target piston with honey, then repeat. The entire target group should return together.
4. While the target piston is being carried, activate its own head. Its local stroke should continue relative to its own base.
5. Repeat with the target a `ClassicPistonBlock_5`.
6. Confirm the long piston releases the target group at the retracted endpoint and the target group remains a valid, independently movable UCH group.
7. Re-test `ClassicPistonBlock` one-cell behavior and pickup of normal blocks to ensure the 1.3.2 fix remains unchanged.
