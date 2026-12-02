# Changelog

## 2.10.0 - 2026-12-02

### Added

- On the Assign, Schedule and Work tabs, a pawn's settings in other presets now follow the default preset until you change them there. Changing a setting in a preset keeps your value. Setting it back to the default preset's value makes it follow again.
- The preset menu has a "Make … follow … again" option that puts every pawn's settings in the open preset back on the default preset.
- The preset buttons now appear in a strip at the bottom of the [LFS] UI Rethemed - Work, Schedule and Animals tabs.
- With EPrime's WorkRoles, the preset buttons now appear at the bottom of its Work tab. Work presets save and restore each pawn's roles. For pawns with roles, WorkRoles sets the priorities, so presets no longer try to change them.

### Changed

- Presets from older saves keep all their values until you use the new follow option on them.
- Switching from the default preset to another preset, including turning emergency mode on, first saves the default preset's current values.

## 2.9.4 - 2026-12-02

### Fixed

- Deleting a preset that an emergency level used now switches that level to Auto. Before, turning emergency mode off could restore the wrong preset once a new preset took the deleted one's number.
- Deleting a preset also clears a clipboard copied from it.
- Drug, reading and loadout changes made from a float menu on the Assign tab are now kept when you switch presets.
- Presets drop tamed animals, robots and colonists as soon as they die, including colonists who die during a mental break or in a caravan.
- If an update to another mod breaks one of Better Pawn Control Forked's patches, only that feature stops working. The rest of the mod still loads.
- If Weapons Tab Reborn or Progression: Education changes in a way this mod can't use, that integration turns off with one warning in the log. Before, Weapons Tab Reborn errors repeated every frame while Manage Policies was open. A Progression: Education error could stop its classes from being scheduled.
- Fixed the spelling of the emergency mode keybinding name.

## 2.9.3 - 2026-12-02

### Fixed

- Fixed Schedule reopening so colonist areas and timetables edited through other interfaces remain in effect. Explicit preset actions still apply saved values.
- Fixed a cyclic load-order error when sorting a modlist with Achtung!, Vehicle Map Framework and Progression: Education. Better Pawn Control Forked no longer needs to load after Progression: Education.
- Pasting a copied preset into a second preset no longer strips the settings from the first one you pasted into. Copy and paste now affect only the pawns on the map you are viewing.
- With Weapons Tab Reborn, the default loadout button shows Weapons Tab Reborn's default loadout again. Saves from 2.9.0 to 2.9.2 pick up the correct default when loaded.
- Fixed an error when a caravan enters a site that has no map.

### Internal

- Emergency mode records the ids of the presets it stores when switched on, matching the other emergency save paths.

## 2026-10-23

### Fixed

- Restored Chinese Simplified and Japanese translations that displayed question marks, including Japanese keybinding labels.

## 2026-10-14

### Changed

- Added RimWorld 1.7 compatibility while retaining 1.6 support.

## 2.9.2 - 2026-10-06

### Fixed

- Opening Animals or Mechs preserves area, work-mode and control-group changes made through other interfaces, including mech group gizmos.
- BPC and vanilla colonist apparel, food, drug and reading defaults now stay synchronized. Saved BPC defaults remain supported, and deleted default references fall back to valid policies.
- Prisoner, slave and animal defaults remain separate from colonist defaults.
- Mech presets skip missing saved work-mode definitions.

### Added

- With WVC - Work Modes active, BPC skips direct mech work-mode restoration by default. The mod settings option allows BPC to restore modes again; group and area presets remain active.
- Added production-source regression checks for tab opening, WVC ownership and default-policy wiring to release validation.

### Validation

- Automated validation results are recorded in `TESTING.md` and the Workshop implementation tickets.
- In-game UI, WVC gameplay and save/reload validation for this release remain pending.

## 2.9.1 - 2026-09-05

### Fixed

- Fixed the Assign tab reopening path so it preserves policy values changed through other interfaces until a BPC policy is explicitly selected.

### Validation

- Release build and local runtime deployment passed on 2026-09-05.
- Source and runtime DLL versions are `2.9.1.0`; SHA-256 hashes match, runtime `About/Version.xml` reports `2.9.1`, required folders are present, and no runtime PDB files were deployed.
- User-confirmed RimWorld Dev Quicktest passed for this change set.
- The full in-game compatibility and profiling matrix remains pending.

## 2.9.0 - 2026-08-28

### Added

- Added schema 2 migration for original Better Pawn Control and pre-2.9 fork saves, with one deterministic migration summary.
- Added dependency-free core tests, pinned build dependencies, Windows validation workflow, and deterministic local ZIP packaging.
- Added original-mod incompatibility metadata and runtime duplicate-patch protection.

### Changed

- Moved persistent policy, link, default, emergency, clipboard, and active-map state into the current world component.
- Stored work types and Work Tab work givers by `defName`, retaining unresolved optional-mod records across saves.
- Stored emergency selections by policy ID and fall back once to policy 0 when a selected policy was deleted.
- Hardened Combat Extended, Compositable Loadouts, Work Tab, and Progression: Education reflection failures so only the affected integration disables.
- Reduced pawn-table roster enumeration and cached immutable UI textures.

### Fixed

- Fixed null pawn links crashing guest, recruitment, faction-change, and slave lifecycle patches.
- Fixed gravship and single-colony map transitions so links and active policy selections move together and replace stale destination defaults.
- Fixed schedule interruption tracking so area and timetable changes accumulate.
- Preserved weapons, robots, loadouts, and other optional feature data while integrations are unavailable.

### Removed

- Removed the stale root assembly, forced garbage collection, static persistent manager collections, and unused `Pawn.Tick` publicizer configuration.


## 2026-05-11

### Fixed

- Prevented Better Pawn Control from logging repeated `Could not find player faction.` errors while RimWorld has no player faction during startup or early map setup.

## 2026-05-02

### Added

- Added runtime pawn capability checks so DLC and modded humanlike pawns can participate only in the policy systems they actually support.
- Added optional Progression: Education schedule syncing, based on Machado's BetterPawnControl ProgressionEducation Patch, so class timetable updates are mirrored into BPC schedule links when that mod is installed.
- Added optional load ordering after FSF Complex Jobs and Progression: Education.
- Added updated README and Steam Workshop description files for the documentation refresh.
- Added optional Outfit Stands Plus Forked integration for assignment preset apparel policy changes.
- Added package-id based compatibility detection for Defensive Positions Forked and Outfit Stands Plus Forked.
- Added optional load ordering after Defensive Positions Forked and Outfit Stands Plus Forked.
- Added Steam Workshop description documentation.

### Changed

- Hardened assign, schedule, work, and weapons policy save/load paths against missing trackers, non-vanilla pawns, removed defs, and custom worktype mods.
- Improved Work Tab integration failure handling so reflection or custom workgiver failures skip the affected inner priorities instead of breaking policy application.
- Hardened assignment policy loading so missing saved policies keep the pawn's current valid policy before falling back to BPC defaults.
- Changed Outfit Stands Plus triggering to be conservative: BPC only queues a stand use when the assigned stand is reachable and contains wearable policy-compatible apparel.
- Prevented Outfit Stands Plus triggering while pawn gear-flow jobs are active or queued, including Defensive Positions, Gear Up And Go, wear apparel, and remove apparel jobs.
- Removed the machine-specific post-build copy command from the project file.
- Rewrote the README for the forked 1.6 compatibility work.

### Fixed

- Fixed humanlike policy cleanup so valid modded or DLC-controlled pawns are not removed just because they are not vanilla colonists.
- Fixed schedule serialization to resolve time assignment defs by name and repair missing or short schedules when modded defs are unavailable.
- Fixed assignment inventory stock saving to use the provided inventory tracker instead of rereading the saved pawn field.
- Fixed the schedule policy load path so it no longer depends on calling a protected pawn tick method.
