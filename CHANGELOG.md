# Changelog

## 1.3.0
- Added `ClassicPistonBlock_5`: a separate sticky classic piston with a 5-cell continuous stroke. It uses SmoothStep/Ease-In-Out timing; the original `ClassicPistonBlock` remains 1 cell and `ClassicPistonBlock_2` remains the non-sticky diagnostic variant.
- Added physics-transform synchronization after placement, at the start of PLAY/SUDDENDEATH, and before head overlap searches. This is intended to remove the need to manually activate every piston once before the first proper interaction.
- Registered and cleaned up the `StartPhaseEvent` listener for ClassicPiston controllers.
- Kept `<DeployToProfile>true</DeployToProfile>` in the project file so builds deploy into the configured r2modman BepInEx profile.
- `PistonBlock` and `TriggerPistonBlock` remain unchanged.
- Source-only revision; compile and verify in-game before treating these changes as confirmed.

## 1.2.9 (diagnostic test revision)
- Added `ClassicPistonBlock_2` as a separate custom block; the original `ClassicPistonBlock` remains registered and keeps its sticky-head behavior.
- `ClassicPistonBlock_2` uses a non-sticky metal head sprite and disables automatic capture/pull. It still pushes objects and pre-built honey groups through the existing group-push code.
- Added a separate embedded asset for the non-sticky head.
- `PistonBlock` and `TriggerPistonBlock` remain unchanged.
- Source-only test revision; in-game verification is required.

## 1.2.8 (test revision)
- ClassicPiston now registers additional honey-linked blocks added to the captured payload after the first block has been caught.
- Pushing ahead processes a whole honey AttachmentGroup and moves only its top-level transforms, avoiding partial group pushes and double movement of nested members.
- On release, payload roots are detached from the piston before UCH AttachmentGroups are rebuilt, preventing temporary piston motion from being mistaken for the payload's own mobile root.
- The piston-side group is rebuilt with the piston base explicitly kept as its root; the released payload's internal honey links are rebuilt as a separate group.
- PistonBlock and TriggerPistonBlock remain unchanged.
- Source-only test revision; in-game verification is still required.

## 1.2.7
- ClassicPiston stays classified as a mobile block while idle so UCH HoneyPiece can add honey links to its attachment group.
- Capturing a block now merges its existing honey AttachmentGroup with the piston group, so the head can carry a chain rather than only the first Placeable.
- Original transform and Placeable parent relationships are saved and restored when the head retracts.
- The piston-to-payload attachment edge is split on release while preserving the payload's internal honey group and any separate piston-side group.
- Candidate blocks already parented within their own honey group can be captured.
- Removed machine-specific paths from the project file; build paths are configurable.

## 1.2.6
- Reverted the 1.2.5 shaft collider and persistent mobile classification.
- Restored 1.2.4 local-head motion, simultaneous base/head movement, and 1x1 overlay pushing.

## 1.2.5
- Experimental AttachmentGroup/mobile-state and shaft-collider changes; pushing regression led to reverting to 1.2.4 behavior.

## 1.2.4
- ClassicPiston head positions stored relative to the current base Transform.
- Supports simultaneous base movement and head extension/retraction.

## 1.2.2
- Single Placeable base with child head and rod; sticky head and 1x1 push cap.
