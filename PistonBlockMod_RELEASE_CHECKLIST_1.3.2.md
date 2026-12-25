# Release checklist — PistonBlockMod 1.3.2

## Confirmed by user in 1.3.2

- [x] User reports that all piston variants in 1.3.2 have been tested.
- [x] Honey attachment works normally.
- [x] Picking up an ordinary block from a honey chain no longer causes the previously reported game crash.
- [x] No severe remaining problems have been identified by the user at the time of release preparation.
- [x] `PistonBlock`, `TriggerPistonBlock`, `ClassicPistonBlock`, `ClassicPistonBlock_2`, and `ClassicPistonBlock_5` are present and registered in source.

These checkmarks record the user's report; they do not imply that every possible multiplayer, orientation, or stress combination has been independently verified in this environment.

## Static package checks

- [x] Plugin metadata reports version `1.3.2`.
- [x] All five block classes are registered.
- [x] All declared embedded PNG resources exist in `assets/`.
- [x] `PistonBlockMod.csproj` targets `net48`.
- [x] `<DeployToProfile>true</DeployToProfile>` is present.
- [x] ZIP contains source and assets; no DLL/PDB is included.
- [x] README and changelog describe 1.3.2, not the earlier 1.3.1/1.3.0 state.
- [x] GDD and technical history are included.

## Keep an eye on (not current release blockers)

- Dense rows of multiple pistons and perpendicular piston arrangements previously had minor edge cases. No severe problem is currently reported; only reopen this item when a concrete reproducible case appears.
- Complex multiplayer/network interactions were not separately documented in a full test matrix.
- Do not add speculative physics lifecycle hooks or mobile-root refactors while current behavior remains stable.

## Build and deployment on the user's machine

1. Build `PistonBlockMod.csproj` with the intended game path and r2modman profile.
2. Confirm `BepInExDir` points to the profile used to launch the game.
3. Confirm the build copies `PistonBlockMod.dll` into `BepInEx/plugins/` because `DeployToProfile=true` is enabled.
4. Launch UCH and verify the loaded plugin version is `1.3.2`.
5. Keep a copy of the working 1.3.2 ZIP before any future code changes.

## Release status

`1.3.2` is the user's tested working baseline. This archive is a release-source/documentation package with no gameplay-code edits. A new runtime version should only be created for a specific, reproducible bug or an explicitly requested feature.
