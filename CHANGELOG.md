# Changelog

## 1.3.4 (long piston group-return test)
- `ClassicPistonBlock_5` now checks for a sticky payload at each physics step while extending, after the head and pushed objects have advanced by the same step. This closes the gap where a mobile piston was contacted mid-stroke but was no longer directly in front of the head at the final endpoint.
- Independent mobile `AttachmentGroup` roots are carried temporarily as Transform children without merging or rewriting their UCH groups, ParentPiece graph, or nested piston controllers.
- This per-step capture is enabled only for `ClassicPistonBlock_5`; the one-cell `ClassicPistonBlock` and `_2` keep their previous capture timing and behavior.
- Intended to fix intermittent retraction when a five-cell piston pushes another mobile piston/group that was contacted before the final stroke endpoint.
- Source-only test revision; compile and verify in-game.


## 1.3.3 — test build: long piston carries independent mobile groups
- Only `ClassicPistonBlock_5` enables temporary carry of a separate mobile `AttachmentGroup`.
- The target group's root Transform is temporarily parented to the long piston's base; `Group`, `TopParent` and `ParentPiece` are not merged or rewritten.
- The root follows the long head during extension/retraction and is restored to its original Transform parent at release.
- Original collision-ignore states between host head/base colliders and the carried group's colliders are saved and restored.
- Harmony motion-controller lookup follows UCH `ParentPiece` links instead of Unity Transform ancestry, so a temporarily transform-parented root continues to use its own piston controller.
- The independent mobile group is treated as temporary payload, not as a permanent 1x1 cover.
- Ordinary `ClassicPistonBlock` and `_2` retain the 1.3.2 capture path. `PistonBlock` and `TriggerPistonBlock` are unchanged.
- Not compiled or verified in-game in this environment.

## 1.3.2 — user-confirmed baseline
- User confirmed that honey attachment works and picking up blocks from honey chains no longer crashes.
- `IsMobileBlock` classification is restricted to the actual mobile root; ordinary group members inherit movement through the native `ParentPiece` hierarchy.

## 1.3.1 — regression isolation
- Removed the additional global `StartPhaseEvent` listener and extra physics synchronization introduced in 1.3.0 after regressions were reported.
- Restored the 1.2.9 lifecycle behavior while retaining the five-cell variant.

## 1.3.0 — regression
- Added five-cell variant and additional physics synchronization/start-phase handling.
- User reported that chained piston pickup could crash and honey attachment regressed. Do not reintroduce the global start-phase synchronization without reproducing and testing those interactions.

## 1.2.9 — working one-cell/diagnostic baseline
- User later confirmed that the correctly deployed 1.2.9 worked; previous tests around 1.2.4/1.2.7 were uncertain because the profile had not always been deployed with the intended build.
- Added the non-sticky diagnostic `ClassicPistonBlock_2`.

## 1.2.8 — unsuccessful honey attempt
- Tried group-wide pushing and rebuilding attachment groups on release; user reported that it did not solve the honey behavior. Do not assume those changes are a proven fix.

## 1.2.7 — classic piston baseline for later changes
- Added the then-current classic piston implementation and honey group handling.

## 1.2.5 / 1.2.6 — regression and rollback
- Experimental mobile/shaft behavior in 1.2.5 caused pushing regressions.
- 1.2.6 reverted those changes and restored the preferred 1.2.4 movement behavior.

## 1.2.4
- Preferred working basis during early classic piston coordinate/movement work; stores head position relative to the current base so external base movement does not keep using the old world position.
