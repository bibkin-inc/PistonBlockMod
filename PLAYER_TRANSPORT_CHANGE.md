# Player transport

The piston exposes its actual displacement velocity through the game's native
PhysicsModifier.ModType.BaseMotion. This is the same type consumed by UCH's
CharacterRaycaster for MovingPlatform surfaces. Harmony postfixes add the
modifier to both Placeable physics-modifier accessors for the piston and for
honey-attached blocks parented under it.

The character is not parented to the piston. Walking away and jumping remain
under the game's normal character controller.

Suggested checks:
1. Stand on the piston and extend/retract it vertically.
2. Rotate it and test horizontal/diagonal movement.
3. Jump or walk off while it is moving.
4. Stand on a block attached by honey and test transport.
5. Repeat with PistonBlock and TriggerPistonBlock.
