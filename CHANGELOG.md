# Changelog

## 1.2.4
- ClassicPiston head retracted and target positions are stored relative to the current base Transform, not cached world coordinates.
- Head movement is recomputed from the moving base every physics step, allowing the base and head to move simultaneously when another piston pushes the assembly.
- The child head Rigidbody2D is synchronized with the hierarchy Transform before movement.
- Pushing in front of the head uses only the head's own extension delta, avoiding duplicate pushes from movement inherited from the base.
- BaseMotion tracks the actual world displacement of the head, including movement inherited from the base.
- Based on the user's 1.2.2 source; supersedes the earlier failed 1.2.3 attempt.

## 1.2.2
- Rebuilt ClassicPiston so the base is the only Placeable.
- Moving head and rod are ordinary child GameObjects; head has only SpriteRenderer, BoxCollider2D and Rigidbody2D.
- Removed the secondary Placeable clone, metadata, child-piece registration and AllPlaceables workarounds for the head.
- The single base Placeable owns any real blocks caught by the moving head; their positions follow the head's per-step displacement.
- Fully qualified UnityEngine.Object calls to avoid ambiguity with System.Object.
- Existing PistonBlock and TriggerPistonBlock source behavior is unchanged.

## 1.2.1
- First fix for ClassicPiston's duplicate visible block, still using a cloned Placeable head.

## 1.2.0
- Initial ClassicPiston experimental implementation.
