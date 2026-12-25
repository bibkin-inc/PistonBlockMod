# PistonBlockMod — technical change history and do-not-repeat notes

Purpose: preserve the technical reasoning behind regressions and fixes so future changes do not reintroduce known problems. User-confirmed behavior is distinguished from hypotheses and unverified work.

## Current base

- `1.3.2` is the user-confirmed working base for ordinary ClassicPiston honey attachment and pickup: honey attachment works and picking up a block from a honey chain no longer crashes.
- The remaining reported issue is specific to `ClassicPistonBlock_5`: it sometimes fails to return another piston after pushing it.
- `1.3.4` is an experimental targeted fix for this long-piston-only case. It is not yet user-tested.

## Confirmed and important implementation decisions

### Mobile root vs. ordinary group members (1.3.2)

- Only the actual root `Placeable` of a ClassicPiston mobile group should report the piston as `IsMobileBlock`.
- Ordinary blocks in the group inherit movement through UCH's native `ParentPiece` / `GetPhysicsModifiers` path. They should not each claim to be separate mobile roots.
- This change stopped the crash when picking up ordinary blocks from honey chains; the user confirmed it works.
- Do not broaden `IsMobileBlock` back to all blocks in the group. Do not remove or casually rewrite the 1.3.2 `IsMobileRootSurface` rule.

### Why not merge two independent mobile AttachmentGroups

- UCH `AttachmentGroup.MergeGroups(g1,g2)` returns `null` if both groups have different non-null `TopParent` roots.
- A long piston pushing a second piston can therefore move it physically but fail to register it as return payload if the controller blindly tries to merge their groups.
- Do not call `ForceAddLink`, `AddLink` or `MergeGroups` to force two independent mobile roots into one group. This can corrupt `TopParent`, ParentPiece parenting and later pickup/splitting.

### Temporary carry design in 1.3.3/1.3.4 (unverified)

- Enabled only for `ClassicPistonBlock_5`.
- When the target has its own `AttachmentGroup.TopParent`, the long piston temporarily reparents only that root's Unity Transform under the host base. It deliberately leaves the target's UCH `Group`, `TopParent` and `ParentPiece` graph unchanged.
- Root position/rotation are maintained relative to the long piston head. Child objects continue to follow the target root.
- The target's own Rigidbody2D positions are synchronized after the root Transform is moved.
- Existing IgnoreCollision states between host head/base colliders and carried-group colliders are saved and restored rather than blindly set back to false.
- The separate mobile group is always temporary payload, not a permanent cover.
- This approach still requires in-game verification, especially a target piston with its own head extended and a target group that already has honey children.

### Physics controller lookup in 1.3.3/1.3.4

- UCH movement inheritance follows `Placeable.ParentPiece`, not arbitrary Unity Transform ancestry.
- During independent carry, a target root's Transform becomes a child of the host piston, but its `ParentPiece` stays unchanged. `GetComponentInParent<ClassicPistonController>()` would then incorrectly discover the host controller for the carried root.
- The 1.3.3 Harmony helper resolves controllers along the `ParentPiece` chain. This matches UCH's actual attachment hierarchy and lets the carried root keep its own controller.
- Do not revert this to Transform-only lookup while the temporary independent-group parenting is used.


### Per-step contact registration in 1.3.4 (unverified)

- The long piston now performs a narrow front-face scan on each fixed update while extending, after it has pushed encountered objects and advanced the head by the same delta.
- This scan is restricted to independent mobile groups (`AttachmentGroup.TopParent != null`, or a mobile Placeable with no group). Ordinary static blocks keep the prior endpoint-only capture behavior, avoiding a broad change to the one-cell piston or to static-block handling.
- The purpose is to catch another piston at the moment it is contacted during the five-cell stroke. The previous endpoint-only scan could miss it if it was pushed but no longer occupied the small scan area at full extension.
- This is not a confirmed fix until the user tests a target piston at several distances along the stroke, including one with its own honey group and its head extended.

## Regressions and approaches to avoid

### 1.3.0 — global physics sync / StartPhaseEvent regression

- Added extra `StartPhaseEvent` listener and broader `Physics2D.SyncTransforms` calls to improve first detection.
- User reported that chained pistons crashed on pickup and honey attachment stopped working.
- 1.3.1 removed those additions and restored the earlier lifecycle path.
- Do not reintroduce global start-phase collider enabling or broad per-piston synchronization without a specific reproduction and regression testing of honey groups and nested pistons.

### 1.3.1 — incomplete pickup correction

- Honey sticking returned, but pickup of even an ordinary block from a chain still crashed.
- This was fixed in 1.3.2 by correcting mobile-root classification. Do not assume the restored honey behavior alone is sufficient.

### 1.2.8 — unsuccessful full-group rewrite

- Attempted to move whole honey AttachmentGroups and rebuild links after release.
- User reported that this did not fix the requested behavior. Do not copy its group-rebuild approach forward as a known-good solution without testing.

### 1.2.5 / 1.2.6 — movement regression / rollback

- Experimental mobile-state and shaft-collider changes in 1.2.5 caused pushing regressions.
- 1.2.6 rolled those changes back and restored the preferred 1.2.4 behavior.
- Avoid speculative collider and mobile classification changes that affect all piston types when the bug is isolated to one variant.

### Version/deployment pitfalls

- A ZIP or build number does not prove that the same DLL was loaded in the game. Previous tests were confusing because `DeployToProfile=true` was missing in one delivered project; the user could still be running an older profile DLL.
- Keep `<DeployToProfile>true</DeployToProfile>` in the project and verify `BepInExDir` points to the active r2modman profile.
- On each test, confirm the plugin version in the BepInEx log if available. If Player.log does not record a crash, do not assume absence of an error message proves the attempted DLL loaded.

## Safe rules for future edits

1. Treat 1.3.2 as the baseline for ordinary one-cell piston behavior and group pickup.
2. Keep long-piston-specific behavior behind a property enabled only by `ClassicPistonBlock_5`.
3. Do not merge independent mobile `AttachmentGroup` roots by force.
4. Keep `Group` and `ParentPiece` unchanged while a separate mobile group is temporarily carried; restore the original Transform parent and collision states on release.
5. If changing physics lookup, follow the actual UCH `ParentPiece` chain and test both root and nested piston controllers.
6. After any change, test: ordinary block pickup, a honey group pickup, long piston pulling another piston, target piston with its own head extended, and post-release activation/pickup.
7. Do not mark a change fixed until the user confirms the in-game test.
