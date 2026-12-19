# Changelog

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
