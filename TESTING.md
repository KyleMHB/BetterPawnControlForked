# Testing

## Automated release validation

From the repository root, run:

```powershell
.\deploy.ps1 -Version 2.10.0 -Configuration Release
```

The command restores pinned dependencies, builds the RimWorld 1.6 assembly, runs the dependency-free xUnit suite and production-source regression scripts, parses all XML, checks English translation key uniqueness, verifies version agreement, stages only allowed package files, strips PDBs, and creates a deterministic ZIP in `artifacts/`. It requires the .NET 8 SDK and PowerShell 7.

Expected result:

- Release build: zero warnings and zero errors
- Core tests: all pass
- Package: `artifacts/BetterPawnControlForked-2.10.0.zip`
- ZIP roots: `About`, `Common`, `v1.6`, and `LoadFolders.xml`
- Assemblies: only `v1.6/Assemblies/BetterPawnControlForked.dll`

Observed on 2026-08-28:

- Release build passed with 0 warnings and 0 errors.
- 11 core tests passed.
- XML, translation key, metadata, DLL version, and package-content validation passed.
- Two consecutive package runs produced SHA-256 `16591E0BD855D3638D5B9E540D983F464BF2FEA31369A666339FA9B2F1AD29DC`.

## In-game smoke validation

For translation changes, run `dotnet test Tests/BetterPawnControlForked.Core.Tests.csproj --filter FullyQualifiedName~LocalizationTests` from the repository root. The six cases check strict UTF-8 decoding, XML parsing, unique keys, localized text, question-mark corruption, and the original Chinese Simplified and Japanese Auto/Rename labels. The release command also runs these cases as part of the existing test suite.

The restored translations come from `voult2/BetterPawnControl` commit `7cfc247ca1981f3037a6f5693deec061ee5e4564`, with the fork's identifiers and product name retained. In RimWorld, select each language and check Default, Rename, settings, emergency tooltips, and Japanese keybinding labels for readable text.

- User-confirmed RimWorld Dev Quicktest: passed for the 2.9.1 change set.

This smoke test does not replace the compatibility and profiling matrix below.

## Required in-game 1.6 matrix

Record the RimWorld build, DLC set, mod versions, result, and relevant `Player.log` excerpt for each run.

- [ ] New vanilla 1.6 colony with Harmony only.
- [ ] Load, save, and reload a pre-2.9 fork save.
- [ ] Replace original Better Pawn Control with the fork and verify automatic preset import.
- [ ] Start a second colony without restarting RimWorld and confirm no state leakage.
- [ ] Exercise guest departure, refugee completion, faction change, slave conversion, and slave purchase.
- [ ] Create non-default policies in every tab, perform gravship takeoff and landing, and confirm active selections and emergency state survive.
- [ ] Test two home maps plus a temporary encounter and confirm no unrelated state migration.
- [ ] Remove an optional integration, save, restore it, and verify its presets return.
- [x] Delete presets assigned to both emergency levels and confirm fallback to policy 0. (Work presets: `bpc-fixes` through the manager, `ui.delete-button` through Manage Policies' delete button.)
- [ ] Work Tab with FSF Complex Jobs.
- [ ] Outfit Stands Plus Forked with Defensive Positions Forked.
- [ ] Combat Extended loadout save and apply.
- [ ] Compositable Loadouts save and apply.
- [ ] Progression: Education class schedule synchronization.
- [ ] Smoke-test Animal Tab, Numbers, WeaponsTabReborn, Misc. Robots, Assign Animal Food, and Children, School and Learning.
- [ ] Confirm no new BPC errors, repeated warnings, stuck quests, reset priorities, or lost policies in `Player.log`.

## Default-preset inheritance and tab integrations (unreleased)

Ran on 2026-12-02: Release build (0 warnings, 0 errors), 26 xUnit tests, `PolicyDefaultsRegressionTests.ps1` (44 checks), `MechWorkModeRegressionTests.ps1` (16 scenarios) and the portable half of `TabStateOpenRegressionTests.ps1`, all passing under Windows PowerShell 5.1.

Not run: `ScheduleTabOpenRegressionTests.ps1` (its test doubles were updated for the new calls but need PowerShell 7 to compile), the compiled-IL halves of `TabStateOpenRegressionTests.ps1` and `AssignTabOpenRegressionTests.ps1` (they need a 1.6 `Managed` folder, and the installed game cannot load them), and `deploy.ps1`.

With Progression: Education, class hours live in the default preset and are removed from non-default presets on load, so a pawn with classes keeps an overridden schedule in other presets.

### In-game runs, 2026-12-02

RimWorld 1.7.5000 rev1275, seed 1. The working tree's runtime folders were installed after backing up the 2.9.4 installation to `.scratch/devtests-inheritance/previous-runtime-2.9.4.zip`. Every run logged 0 errors and 0 warnings.

- **Existing batches on the new build:** `bpc-assign` 7 of 7, `bpc-work-schedule` 5 of 5 and `bpc-fixes` 7 of 7 passed (runs `20261202-221837-bpc-assign-s1-9543cc36`, `20261202-221850-bpc-work-schedule-s1-4cd4d9bc` and `20261202-221853-bpc-fixes-s1-bba4f2c8`).
- **`bpc-inheritance`, mod set `default`, run `20261202-222140-bpc-inheritance-s1-a4e74dec`:** 12 of 12 passed.
  - Assign: Battle kept its own reading policy and took the default's new outfit. A reading policy set back to the default's value followed the default's next change.
  - Schedule: Battle kept its own area and took the default's new timetable.
  - Work: Battle kept Hauling 4 and took the default's new second priority. That also held when Battle was opened straight from another non-default preset.
  - The follow option put Assign, Schedule and Work back on the default's values, and Battle followed the default's next change.
  - A preset whose links were marked as from an older save kept its values until the follow option, then followed.
  - A pasted preset kept the copied override and followed the default for the rest. Pasting into the default left no default link marked as following.
  - Emergency on from the default, after unsaved edits, restored those edits when turned off.
  - After a save and reload, which settings follow, the override and an older-save preset were all unchanged.
  - Work types a pawn can't do are not stored, so they never appear in the following list.
- **`bpc-lfs`, mod set `lfs` (LFS Core, Schedule, Animals and Work), run `20261202-222958-bpc-lfs-s1-c9be32e3`:** 6 of 6 passed, plus screenshots.
  - On each themed tab, the BPC row drew once per frame in the bottom strip, inside the window, and the vanilla row never drew.
  - Closing the themed Schedule tab saved the new area into the active preset.
  - With each LFS tab switched off in its settings, the vanilla row returned, drawn once per frame.
- **`bpc-workroles`, mod set `workroles` (LFS Core, Schedule, Animals, Work and WorkRoles, the same combination as the player's list), run `20261202-223448-bpc-workroles-s1-5a3232a2`:** 7 of 7 passed, plus a screenshot.
  - The default restored role 1. The no-roles preset unmanaged both pawns and restored Hauling 4 / Cleaning 1, which still held 250 ticks later.
  - BPC's row drew once per frame at the bottom of WorkRoles' Work tab.
  - Closing that tab saved a role change into the active preset.
  - After a save and reload, the no-roles preset's empty role list loaded as empty, not null, and still unmanaged the pawns. The default restored each pawn's roles.
  - A Harmony prefix on `SetPriority`, registered above WorkRoles' blocking prefix, counted 66 writes to role-managed pawns over the batch: 64 from the harness's `Kit.Worker`, none whose stack passed through BPC's DLL, and 2 from neither. BPC's only `SetPriority` call (`WorkManager.LoadPawnPriorities`) returns before it for managed pawns.
  - WorkRoles' "manages priorities" notice appears in this batch and names Better Pawn Control Forked. The writes it counts are `Kit.Worker`'s: it sets every priority after WorkRoles has already taken the new pawn, and the dev test DLL loads inside BPC's mod folder, so WorkRoles names BPC. A probe at WorkRoles' own priority (800) saw none of these writes, because WorkRoles' prefix skips later prefixes.

```powershell
dotnet build DevTests/BetterPawnControlForked.DevTests.csproj -c Release
python tools/bpc_test.py run bpc-inheritance --seed 1
python tools/bpc_test.py run bpc-lfs --mods lfs --seed 1
python tools/bpc_test.py run bpc-workroles --mods workroles --seed 1
```

The `lfs` and `workroles` sets are not in `run-all`; run them at release and after an LFS or WorkRoles update. Screenshots go to `BetterPawnControlForkedTests/screenshots` in the harness's save-data folder.

The `bpc-inheritance` cases call the managers, the follow option and Copy/Paste directly, and open and close tabs through `MainTabsRoot`. The batches below click the buttons.

### Click, upgrade, lifecycle and load-order runs, 2026-12-02 (2.10.0)

RimWorld 1.7.5026 rev1164, seed 1, the 2.10.0 build. `bpc-ui`, `bpc-upgrade` and `bpc-lifecycle` are in `run-all`; `bpc-loadorder` needs its own mod set. A click is a Harmony postfix on `Widgets.ButtonTextWorker` or `WidgetRow.ButtonIcon` that reports one press during a real draw, so the code behind the button runs as it does for a mouse click. A menu option is chosen through `FloatMenuOption.Chosen`, then the menu closes, which runs BPC's `PostClose` patch.

- **`bpc-ui`, mod set `default`, run `20261202-233948-bpc-ui-s1-890abd3d`:** 7 of 7 passed.
  - The preset button in the Assign, Schedule and Work rows opens the preset menu, and choosing a preset applies it. The follow option in the menu puts a preset back on the default's values.
  - Assign's drug-policy dropdown sets the colonist's policy and saves it into the active preset.
  - Manage Policies' delete button removes a Work preset used by both emergency levels and copied to the clipboard. Both levels fall back to id 0 and the clipboard empties.
  - The play-settings emergency button turns emergency on with level 1's Work preset, and pressing it again brings back the default and its priorities.
- **`bpc-upgrade`, mod set `default`, run `20261202-234003-bpc-upgrade-s1-19f2704d`:** 4 of 4 passed. Between saving and loading, the batch rewrites the save into 2.9.2's format: it removes every `tracksDefault`, `inheritedFromDefault` and `workRoles` entry, and turns the default loadout id -1 back into 0. The old preset's links load as not following the default, keep their outfit, area and priorities, and emergency level 1 still points at it. The follow option then puts the preset on the default's values, and a second save and reload keeps that. This is not the real 2.9.2 binary: the harness only runs the working tree, so the save comes from 2.10.0 and is stripped back.
- **`bpc-lifecycle`, mod set `default`, run `20261202-234007-bpc-lifecycle-s1-150fc0df`:** 3 of 3 passed. A colonist who dies during a psychotic wander, and one who dies in a caravan off the map, each lose their 6 links. For patch isolation, the batch removes every BPC patch and runs BPC's patch loop again (copied from `Widget_ModsAvailable`'s static constructor with a Harmony reverse patch) while a test prefix makes one class, `TrainingCardUtility_DrawTrainingCard`, throw. BPC logs one "Failed to apply patch" error for that class and applies the other 23. Dead-pawn cleanup still works afterwards, and all 24 classes are applied again for later batches. The forced error is the run's only logged error.
- **`bpc-lfs`, run `20261202-234044-bpc-lfs-s1-67c420ec`:** 7 of 7 passed. The new `lfs.strip-click` case presses the preset button in the themed Schedule tab's strip, chooses Battle, then the default again; each applies.
- **`bpc-workroles`, run `20261202-234114-bpc-workroles-s1-d624f544`:** 9 of 9 passed.
  - `wr.strip-click` uses the strip on WorkRoles' Work tab to switch to the no-roles preset and back; each colonist's roles come back.
  - `wr.notice-not-bpc` switches presets three times, 120 ticks apart, after the setup notices are closed. Nothing wrote a priority for a role-managed colonist, WorkRoles' watcher saw no blocked write from BPC, and no notice named Better Pawn Control. As a control, a priority write from the test DLL reached the watcher, which resolved it to Better Pawn Control Forked (the test DLL loads inside BPC's mod folder), so the check would catch a real write.
- **`bpc-loadorder`, mod set `loadorder` (Harmony, Core, the five DLCs, Vanilla Expanded Framework, Vehicle Framework, BPC, Achtung!, Vehicle Map Framework, Progression: Education), run `20261202-234132-bpc-loadorder-s1-e32870d9`:** 4 of 4 passed.
  - The game's own sorter reports no cycle, and BPC loads before Achtung!. This still holds with a temporary rule that puts Vehicle Map Framework before Progression: Education, standing in for the mods players have that chain them.
  - As a control, adding 2.9.2's rule (BPC after Progression: Education) gives "There is a cyclic mod dependency starting with Better Pawn Control Forked."
  - BPC's patch on Progression: Education's `TimeAssignmentUtility.SetPawnSchedules` is attached. Class schedules themselves were not exercised.

```powershell
python tools/bpc_test.py run bpc-ui bpc-upgrade bpc-lifecycle --seed 1
python tools/bpc_test.py run bpc-loadorder --mods loadorder --seed 1
```

Build the test DLL with `dotnet build` (above) before a run; `run` deploys the last build and does not rebuild it.

If every run sits at the main menu without starting and `Player.log` shows "Tried loading mod with the same packageId multiple times: KyleMHB.BetterPawnControlForked", a second copy of the mod (for example a numbered Workshop copy in `RimWorld/Mods`) is loading instead of the dev folder, so the test runner never starts. On 2026-12-02, seven numbered copies of the author's Workshop mods appeared in `RimWorld/Mods` at 23:10 and were moved to `E:/Steam/steamapps/common/RimWorld-numbered-mods-backup-20261202`.

### Saves from the published 2.9.2, 2026-12-02

The Workshop item holds 2.9.2; 2.9.3 and 2.9.4 were never published, so 2.10.0 meets 2.9.2 saves. The DLL committed at `0310faf` is byte-identical to the Workshop copy (SHA-256 `73c1b53d…427bd`).

1. In a git worktree at `0310faf`, batch `bpc-seed292` (kept in `.scratch/real292/Seed292Batch.cs`, compiled against the 2.9.2 DLL) built the colony and saved it twice through the runner's reloads, run `20261202-235127-bpc-seed292-s1-c498dbc7`. The 2.9.2 runtime folders were copied into the installed mod for that run and the 2.10.0 install restored from a zip afterwards.
2. The two saves were copied to `real292/emergency-off.rws` and `real292/emergency-on.rws` in the harness's evidence folder. Neither holds a `tracksDefault` entry.
3. `bpc-real292` (2.10.0, not in `run-all`, skips without the saves) swaps each save in during a runner reload and keeps the runner's identity value. Run `20261202-235406-bpc-real292-s1-7a068155`: 5 of 5 passed, 0 errors and 0 warnings.
   - Both colonists, the three Old presets and their links loaded. The active presets were as saved, including Work's non-default Old, and the colonists had Old's priorities.
   - Old's links loaded as not following the default. Each preset still gave its saved values when opened.
   - Emergency level 1 still pointed at Old for Work and Assign.
   - The follow option worked on Old, and a later default change reached it; Assign's Old kept its own values. A 2.10.0 save and reload kept all of that.
   - The save made with emergency on loaded with emergency on and level 1's presets active. Turning it off brought back the presets from before.
   - The clipboard is empty after a load. Neither version saves it, so this is expected.

```powershell
python tools/bpc_test.py run bpc-real292 --seed 1
```

### The author's "Kyle Prog" mod list, 2026-12-03

Mod set built from the saved list `ModLists/Kyle Prog.rml` (its `<ids>`, the list the game activates), with the player's 410 mod settings files. It was a temporary set, not committed. Changes from the saved list:

- BPC's `_steam` entry became the dev folder's id, because the Workshop copy is 2.9.2 and has no test runner.
- Eight mods the list names but that aren't installed were dropped, as the game drops them.
- Blueprint Material Debt was dropped: it needs HugsLib, which the list lacks, and the harness won't launch an unmet dependency.
- The order is the one Load Them Last wrote on the first launch. It moves 21 mods and restarts the game, which the harness can't follow.

1,567 mods load. BPC is third from last, after Achtung!, which breaks BPC's load-before-Achtung! rule; the game only warns about that. One launch ran ten batches. Apart from the failure `life.patch-isolation` forces, no error came from BPC. The startup errors the summary counts against BPC are another mod printing the whole mod list.

WorkRoles is in this list. When a colony starts or loads it seeds roles and gives the colonists role sets, and from then on it owns their work priorities: the priorities a test sets don't stay (for example Hauling 2 / Cleaning 2 after setting 1 / 3). Every failure and skip below is a work-priority check. BPC 2.10.0 leaves priorities of role-managed colonists to WorkRoles by design, and `bpc-workroles` covers that path.

| Batch | Result | Notes |
|---|---|---|
| `bpc-assign` | 7 of 7 | |
| `bpc-ui` | 7 of 7 | Every click case, including the Work menu, Manage Policies' delete and the emergency button. |
| `bpc-lifecycle` | 3 of 3 | All 24 patch classes apply with this list; isolation works. |
| `bpc-workroles` | 9 of 9 | Role switching, the strip click and no notice naming BPC, with the full list. |
| `bpc-fixes` | 5 pass, 2 skipped | The skipped paste cases need priorities to hold. |
| `bpc-work-schedule` | 1 pass, 4 skipped | Same. |
| `bpc-inheritance` | 3 pass, 9 skipped | Same; the Assign and Schedule inheritance cases passed. |
| `bpc-upgrade` | 1 pass, 3 failed | Outfits and areas were right in every failed step; only the priorities were WorkRoles'. |
| `bpc-loadorder` | 4 of 4 | Run `20261203-000812-bpc-loadorder-s1-9718844d`. The game's sorter finds no cycle in the whole list, and in the sorted order BPC (349) loads before Achtung! (350). With 2.9.2's rule added back, it reports "There is a cyclic mod dependency starting with Achtung!". The first run's failure here was a test bug: the check read positions after the test had restored the original order. It was fixed and rerun on both `loadorder` (run `20261203-000747-bpc-loadorder-s1-32b9dc72`) and this list. |
| `bpc-real292` | 0 of 5 | Presets, active selections, links and emergency levels loaded as saved; the priorities were WorkRoles' (Hauling 3 / Cleaning 2). The save also comes from a three-mod game, so loading it into this list logs hundreds of faction-relation errors that name the test colony. |

Runs `20261202-235634-bpc-assign-s1-13258aaa` and `20261203-000234` to `20261203-000536` (one per batch).

Still not covered by any batch: a save from 2.9.1 or earlier, [LFS] UI Rethemed - Work timed priorities, Weapons Tab Reborn (not installed), the player's own save, and the strip buttons on the themed Work and Animals tabs.

- [x] Assign: create preset Battle, switch to it, change one pawn's reading policy, switch back to the default, change that pawn's outfit there, then open Battle. Battle shows the new outfit and keeps its own reading policy.
- [x] Set Battle's reading policy back to the default's value, change the default's reading policy, then reopen Battle. It now shows the default's new value.
- [x] Repeat for one Schedule timetable and area, and one Work priority.
- [x] "Make Battle follow Default again" in each tab's preset menu replaces every override with the default's values. (The method the option calls; the menu itself was not opened.)
- [x] Load a save from the published 2.9.2. Existing presets keep their values until the follow option is used. (`bpc-real292`, with saves written by the Workshop 2.9.2 DLL. 2.9.3 and 2.9.4 were never published.)
- [x] Emergency on from the default preset, with edits made outside the tabs beforehand; emergency off restores those edits.
- [x] Copy Battle and paste into a third preset, and paste into the default; check the values that follow the default. (Work only.)
- [x] [LFS] UI Rethemed - Schedule and Animals (and Work with WorkRoles disabled): the BPC strip shows at the bottom, closing the tab saves. Toggle each LFS tab back to vanilla in its settings and confirm the vanilla row returns with no duplicate.
- [ ] In each LFS tab and WorkRoles' Work tab, click the strip's preset button and pick a preset; the preset applies. (`lfs.strip-click` covers the themed Schedule tab and `wr.strip-click` WorkRoles' Work tab; the themed Work and Animals strips are not clicked.)
- [x] EPrime's WorkRoles: the BPC strip shows on its Work tab. Give a pawn roles in preset A and none in preset B; switching restores the roles and, for B, the saved priorities. BPC makes no blocked `SetPriority` call.
- [x] With WorkRoles, switch Work presets a few times and confirm WorkRoles' "manages priorities" notice does not name Better Pawn Control Forked. (`wr.notice-not-bpc`, after closing the notices the fixture triggers; not yet seen in the player's own game.)
- [x] Save and reload with a Work preset where a pawn has no WorkRoles roles; switching to it still un-manages the pawn.
- [ ] With [LFS] UI Rethemed - Work timed priorities, note that its 250-tick reapply overrides preset priorities for pawns with a timed schedule.

## Profiling matrix

Capture before and after samples for policy switching and closing a relevant pawn table. Use the same colony, camera position, active mods, and policy data for each comparison.

| Pawns | Policy switch before | Policy switch 2.9.0 | UI close before | UI close 2.9.0 | Result |
| ---: | ---: | ---: | ---: | ---: | --- |
| 20 | Pending | Pending | Pending | Pending | Pending |
| 50 | Pending | Pending | Pending | Pending | Pending |
| 100 | Pending | Pending | Pending | Pending | Pending |

The release gate remains open until every required in-game row passes and the profiler rows contain measured values.

## Targeted compiled-assembly regression

After building the mod assembly, run:

```powershell
.\Tests\AssignTabOpenRegressionTests.ps1
```

Expected result:

- `PASS: opening Assign does not apply a saved policy.`
- `PASS: explicit Assign policy selection still applies saved state.`

The script loads RimWorld's managed assemblies to resolve the compiled patch method. Pass `-AssemblyPath` and `-ManagedPath` when validating a non-default installation.

## Workshop regression validation for 2.9.2

Observed on 2026-10-06:

- Release build: zero warnings and zero errors.
- xUnit: 20 passed, zero failed or skipped, including nine new policy-default tests.
- Portable tab opening: passed for vanilla Animals, Mechs, Animal Tab and Numbers animal windows.
- WVC: 16 production application scenarios passed, plus settings and package-detection checks.
- Policy-default wiring: 44 checks passed.
- Local compiled tab routes and the existing Assign regression: passed.
- XML, translation uniqueness, version agreement and package-content checks: passed.
- Package SHA-256: `0766B2FBF55F7B7844A89A769BC16D9B0197698252C620EE63BE6D4D0BC5698F`.
- Local deployment on 2026-10-06: installed to `E:/Steam/steamapps/common/RimWorld/Mods/BetterPawnControlForked`; all 27 runtime files match the validated package. DLL version is `2.9.2.0`, metadata is `2.9.2`, and no PDBs are present. The previous installation was backed up under `.scratch/workshop-comments-2026-10-06/deployment-20261006-070646-ac39fdc4/previous-runtime.zip`. RimWorld was running at verification, so a restart is needed to load the new DLL. In-game validation remains pending.

The packaging command runs these portable checks in separate PowerShell processes:

```powershell
pwsh -NoProfile -File .\Tests\TabStateOpenRegressionTests.ps1 -SkipCompiledChecks
pwsh -NoProfile -File .\Tests\MechWorkModeRegressionTests.ps1
pwsh -NoProfile -File .\Tests\PolicyDefaultsRegressionTests.ps1
```

The tab script executes the actual opening patch and session helper with game doubles. The mech script checks WVC detection, settings and the production preset application body. The default script checks the actual manager properties, database patch callbacks and capture/restore methods. The xUnit suite also checks the shared policy-default logic.

With the local game installed, also run the tab script without `-SkipCompiledChecks` to check the compiled routes for explicit selection, outgoing state capture, emergency mode, paste and deleted-preset fallback:

```powershell
pwsh -NoProfile -File .\Tests\TabStateOpenRegressionTests.ps1
```

These checks do not execute Unity UI, Harmony dispatch, WVC jobs or Scribe save/reload. In-game validation for this release remains pending:

- [ ] Change an animal's area outside Animals, reopen the table, then switch presets and back. Repeat with Animal Tab and Numbers.
- [ ] Change a mech's area, mode and group through the inspector/gizmos with Mechs closed, then reopen. Verify those edits survive. Test explicit presets, emergency, paste and deletion fallback separately.
- [ ] With WVC active, verify the enabled-by-default work-mode option skips direct mode restoration. Uncheck it and verify BPC mode control returns. Check destination-group mode behavior and save/reload.
- [ ] Change colonist apparel, food, drug and reading defaults through BPC and vanilla Make default. Check agreement, newly joined pawns, save/reload and deletion fallback. Browsing a policy must not change the default.
- [ ] Confirm colonist default changes preserve existing prisoner, slave and animal defaults.

## Schedule opening regression

The release command also runs the portable Schedule regression:

```powershell
pwsh -NoProfile -File .\Tests\ScheduleTabOpenRegressionTests.ps1 -SkipCompiledChecks
```

With the local game installed, run it without `-SkipCompiledChecks` after building:

```powershell
pwsh -NoProfile -File .\Tests\ScheduleTabOpenRegressionTests.ps1
```

Observed on 2026-10-06:

- Before the fix, the new regression failed because opening Schedule replaced external area B with saved area A.
- After the fix, production opening preserves area B, all 24 live timetable assignments and the current job. It establishes the table session and resets paste UI.
- Production close captures live areas and timetables. Selection round trips restore captured values, and explicit paste applies copied values.
- Compiled routes retain selection, capture before showing the policy menu, close, paste, emergency application, deleted-preset fallback and arrival application.
- Assign, Animals, Mechs, Animal Tab and Numbers opening checks passed.
- Release validation passed with zero build warnings/errors, 20 passing core tests, all portable regressions and package checks. The local 2.9.2 package containing this unreleased fix has SHA-256 `9B6DC9ABF7F7DB658736D789FF4719B087323E3CBC2836E876E27E1B00E3FA21`. It has not been deployed or published.

The script compiles the actual patch, session helper, selection-menu and manager method bodies against game doubles. Outgoing selection capture is executed through the production manager body; its UI wiring is checked in the compiled DLL. Emergency, deletion and arrival checks establish compiled call routes, not gameplay behavior. Unity UI, Harmony dispatch, optional integrations and Scribe save/reload remain unexecuted.

Required in-game checks for this fix remain pending. Record the exact RimWorld build, DLC and mod versions, scenario and relevant `Player.log` evidence:

- [ ] Change a colonist's area through the inspector with Schedule closed, then open Schedule and verify the area remains unchanged. Repeat with live timetable edits.
- [ ] Close Schedule, switch presets and back, and verify areas and timetables were captured. Repeat after external edits while Schedule was closed.
- [ ] Save and reload, reopen Schedule, and verify areas, timetables and active presets.
- [ ] Repeat on another home map and verify the first map's state is preserved.
- [ ] Exercise explicit selection, paste, emergency transitions, active-preset deletion fallback and arrival application.
- [ ] With Progression: Education active, verify class timetable edits survive opening and explicit presets still synchronize classes. Repeat with other affected optional Schedule interfaces in the active mod set.
- [ ] Confirm no new BPC errors or repeated warnings in `Player.log`.

## In-game developer tests

`DevTests/` uses the shared runner in the sibling `RimWorldDevTests` checkout. The game runs in an isolated save-data folder with the `default` mod set from `DevTests/devtests.json` (Harmony, Core, this mod), so the player's mod list, settings and saves are not touched.

Batch `bpc-assign` covers the Assign tab's policy flow. The active-policy button saves the current state, and the menu option loads the selected policy:

- **`bpc.loaded`:** the `DataStorage` world component, the Harmony patches and default policy 0 are present.
- **`bpc.switch-new`:** selecting a new policy keeps the colonists' current settings and makes it active.
- **`bpc.switch-back`/`bpc.switch-again`:** each policy restores its own apparel policy, food policy, hostility response and medical care for two colonists.
- **`bpc.reload`:** policy B, its links for both policies and the active selection survive a save and reload.
- **`bpc.reload-switch`:** after reload, selecting policy 0 still restores its saved policies.
- **`bpc.delete-fallback`:** deleting the active policy falls back to policy 0 and removes its links.

The cases are mechanical. They call the managers' internal methods through `DevTests/Assign/Bpc.cs` (reflection, so the release DLL needs no `InternalsVisibleTo`). They do not click the tab, button or menu.

```powershell
dotnet build DevTests/BetterPawnControlForked.DevTests.csproj -c Release
python tools/bpc_test.py run bpc-assign --seed 1
python tools/bpc_test.py close-session
python tools/bpc_test.py release-check
```

The installed mod must match the working tree's `About`, `Common`, `v1.6` and `LoadFolders.xml`.

### 2026-11-09 run

- **Environment:** RimWorld 1.7.5000 rev1275, seed 1, mod set `default` (3 mods). The working tree was `master` (`d0d5291`) plus the harness files, with the Release DLL rebuilt (0 warnings).
- **Deployment:** the previous 2026-10-06 installation was backed up to `.scratch/devtests-harness/previous-runtime-20261109.zip`. The runtime folders were then copied from the working tree. `deploy.ps1` stopped before packaging because PowerShell 7 (`pwsh`) is not installed, after its restore, Release build and xUnit steps.
- **Result, run `20261109-183139-bpc-assign-s1`:** 7 of 7 passed. Switching restored outfit A/food A/Attack/NoMeds and outfit B/food B/Flee/Best for both colonists. Reload kept the active policy (id 1) and 2 links per policy. Deletion fell back to policy 0 with no links left. `release-check` passed.
- **Earlier attempts:**
  - The first attempt crashed in the launcher, which installed developer DLLs into `<mod>/Assemblies`.
  - Run `20261109-183059-bpc-assign-s1` passed but failed the isolation check, because the runtime manifest hashed `v1.6` as the mod root.
  - Both shared-harness assumptions were fixed in `RimWorldDevTests` before the passing run.
- **Not covered at that point:** the other tabs (Work, Schedule, Animals, Mechs, Weapons), emergency mode (see `bpc-work-schedule` below), copy/paste, optional integrations, multiple maps, the actual UI clicks, and the full mod list.

### Batch `bpc-work-schedule`

Same `default` mod set. It covers the Work and Schedule tabs and emergency mode:

- **`bpc.work-switch`:** each Work preset restores its own Hauling priority and the priority of a second work type both colonists can do (manual priorities on).
- **`bpc.schedule-switch`:** each Schedule preset restores its own allowed area and 24-hour timetable.
- **`bpc.emergency-on`:** with emergency level 1 set to preset B in Work and Schedule, the toggle applies both presets and their saved state.
- **`bpc.emergency-reload`:** emergency mode, the emergency presets, the active presets and the colonists' state survive a save and reload.
- **`bpc.emergency-off`:** turning emergency mode off restores preset 0 and its saved state in both tabs.

The cases are mechanical. They call the tabs' save-then-load flow, set emergency presets as the Manage Policies menu does, and invoke the toggle method that the button and keybind call (`DevTests/Tabs/BpcTab.cs`). They don't click a tab, button, menu or keybind.

```powershell
python tools/bpc_test.py run bpc-work-schedule --seed 1
```

- **2026-11-09, run `20261109-192905-bpc-work-schedule-s1`:** 5 of 5 passed. RimWorld 1.7.5000 rev1275, seed 1; installed mod unchanged from the `bpc-assign` run. The second work type was Cleaning. Preset 0 restored Hauling 1/Cleaning 3, area A and an all-Anything day; preset B restored Hauling 4/Cleaning 1, area B and 8 Sleep hours followed by Work.
- **2026-12-02, 2.9.3 (`6dd935e`):** `bpc-assign` 7 of 7 and `bpc-work-schedule` 5 of 5 passed (runs `20261202-190513-bpc-assign-s1-c26d52aa` and `20261202-190537-bpc-work-schedule-s1-8e77d57b`), seed 1, mod set `default`. No startup errors named the mod. The previous installation was backed up to `.scratch/devtests-2026-12-02/previous-runtime.zip` before the runtime folders were copied from the working tree. These batches do not exercise the 2.9.3 paste, Weapons Tab Reborn default or caravan-arrival fixes; `bpc-fixes` below does.
- **Not covered:** emergency presets for Assign, Animals, Mechs and other tabs. Also not covered: changes made since BPC last saved. The emergency toggle records which presets were active but doesn't save the colonists' current state first, so turning it off brings back each preset's last saved state. Whether that should change is a design question. Also not covered: Schedule opening and closing with external edits, deleted emergency presets, real multiple maps and optional integrations. `bpc-fixes` covers Work paste.

### Batch `bpc-fixes`

Same `default` mod set. It guards the 2.9.3 fixes from the 2026-12-02 review (AUDIT-001, AUDIT-002 and AUDIT-010) and three 2.9.4 fixes (AUDIT-007, AUDIT-008 and AUDIT-009):

- **`bpc.paste-repeat`:** copying preset 0 and pasting it into preset B, then into preset C, leaves both B and C with a link per colonist and the clipboard still on preset 0. The colonists take preset 0's priorities after each paste.
- **`bpc.paste-map-scope`:** a preset-0 link and a preset-C link for another map id survive copy and paste. The clipboard holds only current-map links.
- **`bpc.caravan-no-map`:** the caravan-arrival postfix throws nothing for an unspawned settlement with no map, or for the home map.
- **`bpc.wtb-default-unset`:** the default weapons loadout id is -1 on a new colony, and a saved 0 loads back as -1.
- **`bpc.dead-animal-links`:** a tamed animal saved under Animals preset 0 has one link, and none once it dies. The batch then saves and reloads with the dead animal gone.
- **`bpc.assign-float-menu-drug`:** after a colonist's drug policy changes and `AssignManager.UpdateState` runs, as the float menu's close does, the preset-0 link holds the new policy. Switching to another preset and back restores it.
- **`bpc.delete-emergency-preset`:** a Work preset that is copied and set as both emergency levels' Work preset is deleted through `WorkManager.DeletePolicy` and `AlertManager.OnPolicyDeleted`, as the delete button does. Both levels then read Auto, the clipboard is empty, and a new preset that reuses the deleted id is not picked up.

The cases are mechanical. They call the Work tab's flow and the Copy and Paste methods, invoke the caravan postfix directly and set the saved default in BPC state. They don't click the UI, travel a caravan or load Weapons Tab Reborn. The other-map links use a fake map id, not a second real map.

```powershell
python tools/bpc_test.py run bpc-fixes --seed 1
```

- **2026-12-02, 2.9.3 (`6dd935e`), run `20261202-191121-bpc-fixes-s1-dee6b71e`:** 4 of 4 passed, seed 1. B and C each had 2 links, clipboard zones `0,0`, and both colonists showed Hauling 1/second 3 after each paste. Both other-map links survived. The postfix threw nothing for either parent. The default loadout id was -1 on the new colony and after reloading a saved 0.
- **Not run against 2.9.2.** The cases were written after the fixes and have not been shown to fail on the old code.

### 2.9.4 robustness batch

- **2026-12-02, 2.9.4 working tree:** `bpc-assign`, `bpc-work-schedule` and `bpc-fixes` all passed on seed 1, mod set `default` (runs `20261202-212935-bpc-assign-s1-7d8059dc`, `20261202-212949-bpc-work-schedule-s1-d1a71efa` and `20261202-212953-bpc-fixes-s1-2126934b`). The startup section of `Player.log` held no `[BPC] Failed to apply patch` line, no BPC warning and no exception, so no patch class failed at startup under per-class patching. Classes whose `Prepare` returns false still skip silently by design. The 2.9.3 installation was backed up to `.scratch/devtests-2026-12-02/previous-runtime-2.9.3.zip` before the runtime folders were copied from the working tree.
- **Build:** the Release build had zero warnings, 26 of 26 xUnit tests passed, and the XML, version and packaging steps produced `artifacts/BetterPawnControlForked-2.9.4.zip`. PowerShell 7 is not installed, so these steps ran under Windows PowerShell 5.1. The tab-opening, mech work-mode and policy-default regressions passed there. `ScheduleTabOpenRegressionTests.ps1` did not run because its C# fixture needs PowerShell 7's compiler. 2.9.4 does touch Schedule indirectly: the Progression: Education changes guard a patch on `ScheduleManager.LoadState`, and deleting a Schedule preset now clears its clipboard. CI on `windows-latest` has PowerShell 7 and runs the full `deploy.ps1`, including this regression, once the commits are pushed.
- **2026-12-02, 2.9.4 (`3d1a492` plus the three new cases), run `20261202-215643-bpc-fixes-s1-ab7adba9`:** 7 of 7 passed, seed 1, no errors or warnings logged. The tamed husky had 1 link alive and 0 after death. The drug change ('Social drugs' to 'No drugs') reached the link and survived a preset round trip. The new preset reused deleted id 3, and both emergency levels read id 0 with an empty clipboard.
- **Not covered:** these cases call the managers directly; no float menu is opened, no delete button is clicked and the emergency toggle is not pressed after the delete. They were not run against 2.9.3 to show they fail on the old code. The Weapons Tab Reborn and Progression: Education failure paths were checked by reading the code only, because neither mod is installed.
