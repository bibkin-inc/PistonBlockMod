# Player transport change (1.1.1)

## What changed

The piston now exposes the game's native `PhysicsModifier.ModType.BaseMotion` while its transform is moving. A Harmony postfix adds that modifier to `Placeable.GetPhysicsModifiers()` and `Placeable.GetPhysicsModifier()` for the piston and any glued blocks parented under it.

This follows the same mechanism used by the game's `MovingPlatform`: `CharacterRaycaster` reads the base-motion modifier from the surface under the character, and `Character` adds that motion to its movement. It does not make the character a child of the piston, so walking/jumping off remains under the game's normal character controller.

The modifier uses the piston object's measured displacement from the previous physics step rather than the commanded target velocity. This is intended to match the vanilla moving-platform timing.

## In-game test checklist

1. Stand on the piston and trigger it vertically. Confirm the character rides up and down without sliding off.
2. Rotate the piston and stand on its moving surface. Confirm horizontal and diagonal world-space motion are inherited correctly.
3. Jump while the piston is moving. Confirm the character can detach and follow a normal jump arc.
4. Walk off the side while the piston moves. Confirm the character is not kept attached.
5. Stand on a block attached to the piston through honey. Confirm that block also carries the character.
6. Test both Piston and TriggerPiston, in local play and online if available.

## Validation limits

The supplied decompiled game sources confirm the `BaseMotion` flow through `MovingPlatform`, `Placeable`, `CharacterRaycaster`, and `Character`. A full C# build and in-game physics test could not be run in this environment because the game/BepInEx managed reference DLLs and a C# compiler are not available here. Please run the checklist in-game before treating the behavior as verified.
