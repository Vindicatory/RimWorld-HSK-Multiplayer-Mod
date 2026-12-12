# RimWorld HSK Multiplayer Lab

This project patches Zetrith's Multiplayer for shared-colony co-op on Hardcore SK. The current test build is **v0.1.0-alpha.7** for RimWorld **1.5.4409 (rev1118)**. The Windows lab builds the patch and tests it with a host and a client. [Download and install the alpha](https://github.com/Vindicatory/RimWorld-HSK-Multiplayer-Mod/releases/tag/v0.1.0-alpha.7)

**Windows updates** · Copy `Update-HSK.exe` from the ZIP next to `RimWorldWin64.exe`. Close the game and double-click the updater on both PCs. Use `Update-HSK.exe --play` as a shortcut target to update before launching, or `--silent` for unattended checks (exit code 1 on error). The updater includes alpha releases, verifies the archive against GitHub's SHA-256 digest and updates only `Mods\Multiplayer`. To roll back, close RimWorld and replace that folder with `HSK-Backup\Multiplayer`.

## Project progress

**December 9, 2026 · Alpha playtesting · 646 of 653 player commands verified (99%).** A command counts once both players see the expected result before and after the client rejoins. Across retained runs, **7 commands still need their first paired pass**. The separate estimate for overall co-op readiness remains **about 60%**. Longer campaigns on separate PCs are the next milestone. [Verification history](PROGRESS.md#latest-verification)

| What has been checked? | Result | Scope |
| --- | --- | --- |
| 🟢 Named HSK commands | **197 / 197 have in-game scenarios** | Includes Combat Extended fire modes and ammo, Rimatomics reactor controls and targets, Dubs Bad Hygiene temperature and irrigation, and Work Tab priorities. [Command test plan](COMMAND-TEST-PLAN.md) |
| 🟢 Confirmed gameplay examples | **7 / 7** Work Tab and Extended Loadout commands, **63 / 63** synchronized base-game and DLC settings | Both peers agreed before and after rejoin. Other paired passes include live CE turret bursts, Core SK wreck salvage, and festival start and cancellation. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence) |
| 🟡 Latest paired run | **644 / 653** commands confirmed in this run, **0 desyncs** | All three node-tree cases passed in both phases. Ritual references in ideology drafts and intermittent fixture failures remain under follow-up. [Run details](PROGRESS.md#latest-verification) |
| 🟢 Latest build checks | **407 Multiplayer tests passed offline** | The reformation and test fixture changes await paired confirmation. [Latest verification](PROGRESS.md#latest-verification) |

**What still needs gameplay time?** A manual session with fires and workstations lasted one in-game day without a reported desync. The next checks are longer and involve two separate PCs. [Co-op playtest instructions](#closed-co-op-playtest)

| Readiness milestone | Evidence still needed |
| --- | --- |
| 🟠 **~60% · One shared colony** | Repeat fresh joins and play 30–60 minutes with both players issuing orders. Finish a CE fight, save, reload, reconnect, and continue. |
| ⚪ **80% · Two settlements** | Keep both maps active, switch between them, send a caravan, and reconnect from the second PC. |
| ⚪ **100% · Stable release** | Repeat multi-hour co-op sessions with combat, saves, reconnects, and multiple settlements without crashes or desyncs. |

## Mod compatibility

The [full compatibility table](MOD-COMPATIBILITY.md) covers **181 packages**, including **148** enabled in Quicktest, RocketMan, which the profile excludes, and **32** optional HSK packages. Each recorded issue or fix has a short note with the evidence or the scenario to retest.

| Status | Packages | Meaning |
| --- | ---: | --- |
| 🔴 **Unstable** | 1 | Known compatibility issue or documented simulation risk. |
| ⚪ **Unknown** | 148 | Feature-level co-op verification pending. |
| 🟠 **Fix awaiting retest** | 7 | Targeted fix available. Repeat the affected scenario with both peers. |
| 🟡 **Partially verified** | 25 | Specific two-peer scenarios passed. |
| 🟢 **Stable** | 0 | Relevant scenarios passed in repeated sessions, including save and reconnect where applicable. |

## Quick start

If the `HSK-menu` run is already prepared, double-click `Start-HSK.cmd` or run these commands from the repository root.

1. Run `.\Start-HSK.cmd host menu`. If RimWorld reports that the Steam API is unavailable, select **Ignore** for this local test.
2. Create or load a colony. Open the pause menu, select **Host a server**, and use **Direct** at `127.0.0.1:30502`. Leave **Multifaction** off for shared-faction co-op, including campaigns with several settlements in that faction.
3. Run `.\Start-HSK.cmd client menu`. In the second instance, choose **Multiplayer → Direct** and join `127.0.0.1:30502`.

To join automatically on startup, run `.\Start-HSK.cmd client menu --connect` after the host is listening. Prepared runs enable RimWorld Development Mode and default the Multiplayer host's **Gameplay → Dev mode** setting to on. Multiplayer grants dev tools to the host by default. Select **Everyone** next to **Dev mode** if the client needs those tools during the test.

The launcher defaults to `menu` when that run exists and to `ready` otherwise. Pass an explicit run name to select a different setup. The loopback address is for two clients on one PC. A remote player needs the same game build, DLC, mods, load order, and gameplay settings, plus a host address reachable from their PC.

### Closed co-op playtest

Start with two players on separate PCs and one new shared colony. Use the same pinned [build and profile](#prepare-a-fresh-workspace) on both PCs and keep a separate playtest save. Use a reachable host address for the manual connection above.

- Play for 30–60 minutes. Have both players issue work orders and interact with equipment, workstations, containers, fires, and combat. Record the game day and any interruptions.
- Save, reload on the host, have the guest rejoin, and continue playing. If a desync occurs during ordinary play, choose **Try to resync** and record whether both players could continue and whether the same action triggered it again. Full Quicktest exercises automatic recovery in its own sessions.
- Report the build or manifest, game day, last action and player, the outcome of rejoining, and both `Player.log` files. Include the newest desync archive if one was created. [Collect diagnostics](#diagnose-and-verify-a-run)

## One-click multiplayer Quicktest

Double-click `Start-HSK-Host+Client.cmd` to open the client on the left and the host on the right of the primary Windows monitor. The windows use the monitor's work area, leaving the taskbar visible. The host uses RimWorld's `-quicktest` flag to generate a temporary colony. The client loads its mods in parallel and waits at the main menu until the server has received the colony, then connects to `127.0.0.1:30502`. Select **Ignore** if either instance displays the Steam API startup message.

The launcher uses the dedicated `HSK-quicktest` run, with its own saves and logs. Prepare it once using the current overrides.

```cmd
lab\Lab.cmd Build
lab\Lab.cmd Prepare -Profile HSK -Run quicktest
```

Each launch generates a new colony in Development Mode. Before starting the host, the launcher keeps the newest numbered desync archive for each role and removes older numbered archives from that role's `MpDesyncs` folder. Copy any report you want to keep out of that folder before another run. The server starts paused, ready for manual checks after the client joins. If startup times out, check `.lab/r/HSK-quicktest/Host/Player.log`.

The Quicktest console stays open during and after startup. Type `kill` and press Enter to force-stop all RimWorld instances, including any separate RimWorld session, and close the console. Type `exit` to close only the console. Save your game first if you need to keep the session.

### Run the full Quicktest suite

```cmd
Start-HSK-Host+Client.cmd --test-all
```

Prepare Quicktest with the current build first. The .NET launcher runs profile preflight, the gameplay determinism audit, and both offline test projects. It then starts the host and client with a temporary colony. The host places fixtures and starts the suite once both players join. The in-game bar shows the current phase, scenario, and completed count. Quicktest creates a fresh Multiplayer join point before the planned rejoin, then repeats the suite on the restored colony. Quicktest selects a colonist and opens Bio on the host before the checkpoint. It checks the visible tabs and local theme after reload and includes the `HSK_UI_CHECK` result in the combined report.

Before placing the initial fixtures, Quicktest runs the map until at least three starting colonists are spawned and no Core SK skyfallers or explosions remain for 120 map ticks. It pauses the map before the command tests. The progress overlay shows the landing wait, and the report records the colonist and hazard counts. A landing timeout marks the run incomplete.

After a desync, Quicktest waits for the diagnostic archive and reconnects automatically. It keeps the interrupted result and resumes the remaining scenarios in the same phase. It rebuilds fixtures and repeats successful setup commands only when a remaining scenario needs them. Repeated failures without progress stop recovery. The report records each desync and archive name.

For a shorter run, use `Start-HSK-Host+Client.cmd --test-all --skip-passed`. In run `8445-3279-17360`, both peers reused **459 of 559 scenarios** and ran **100 per phase**. The count in the in-game progress bar reflects the active profile. A full sweep uses `Start-HSK-Host+Client.cmd --test-all`.

Both peers must have passed a scenario before and after rejoin to reuse it. The launcher keeps cases that previously exercised a command still awaiting paired coverage, including known cases that invoke a concrete override of an unconfirmed base method. Quicktest keeps incomplete groups together and runs live checks, their prerequisites, the gate checkpoint and cleanup. Historical passes carry across builds. Only freshly exercised commands can add to paired coverage.

Full Quicktest enables multifaction support and joins the guest to the host's colony before testing. This lets the guest exercise the faction creation command. The launcher also generates a lab-only mod from the installed Core XML. It supplies native turret, mortar and rocketswarm controls replaced by HSK, plus a role with direct assignment. Passing those cases verifies the native Multiplayer callbacks on test objects. The CE turret cases and the Core SK sun lamp use the pack's own controls. Ordinary lab launches disable the fixture mod.

If either peer reports a missing prerequisite, both peers rebuild the fixtures and retry once in that phase. The final report lists each scenario still blocked and its reason. A blocked scenario earns no pass and remains eligible for the next run. After a desync, Quicktest resumes unfinished cases and records the interrupted case as a failure.

Run `--test-all` by itself to refresh the history. A pass on both peers in both phases adds the scenario. A failure in either phase removes its saved pass. Scenarios without a conclusive result keep their previous status.

If the launcher closes before the game finishes, use `lab\Lab.cmd CollectQuicktest` to recover the completed report from both peers. The next full launch also tries to recover it before starting new game processes.

The launcher finalizes the run when both peers report the same completed rejoin attempt. Each peer writes its current results directly to `Quicktest-Results.txt` in its profile folder. This keeps progress and completion available while Unity buffers `Player.log`. The console prints the combined result and the path to `TestAll-<token>.txt` in `.lab/r/HSK-quicktest/`. The report's `Overall result` combines both phases, offline checks, and desync evidence. After the launcher writes the report, the host offers to close both test instances. Exit code `0` requires both game phases and every declared check to pass. Exit code `1` indicates a failure. Exit code `2` indicates an incomplete game run, including a skipped required scenario or a blocked phase. A preflight failure blocks startup. An audit or offline test failure stays in the report while the game checks proceed.

The fixture setup puts concrete under ordinary test buildings, work cells, and hauling routes. Crops, planting spots, growing zones, and the plots around sun lamps and irrigation sprinklers use rich soil. Buildings that require diggable ground also get soil. The setup reserves each footprint before changing terrain and avoids existing structures, zones, water, and pending Core SK skyfaller impacts. Fixture cleanup restores the previous terrain before rebuilding after rejoin. The `fixture-placement` lines report how many cells received concrete or soil and identify missing building definitions or failed placements.

Profile preparation and the multiplayer launchers disable the linked Performance Fish `ListerThings` replacements before the game starts. This keeps the game's normal object lists after a Fishery type index failure was observed in multiplayer. The setting applies to prepared host and client data directories.

Performance Optimizer uses an allowlist in multiplayer. The reviewed DLL may run seasonal plant tint caching and the plant sway shader optimization. The launcher and in-game guard block other options. Preflight checks the DLL identity and both peers' settings and writes `optimizer-audit.tsv`. See the [full option review](lab/PERFORMANCE-OPTIMIZER.md).

Player command coverage counts matching passes on both peers before and after rejoin. The report shows the current run, changes since the latest comparable run, and first confirmations across retained reports and peer inventories. Historical passes may come from earlier builds. Keep the `TestAll-*.txt` reports and the four matching `HSK-CommandCoverage-*.tsv` inventories per run to retain that evidence.

Use the regular launcher for manual sessions. The **Run all desync tests** debug action and `Test-HSK.cmd smoke` remain available for existing saves and logs.

## Prepare a fresh workspace

Use Windows with Git for Windows and `dotnet.exe` on PATH, a .NET SDK that supports C# 12, and an installed copy of RimWorld **1.5.4409**. The stock HSK profile includes Royalty, Ideology, Biotech, and Anomaly. The lab and upstream automated tests also need the .NET 6 runtime. The `.cmd` launchers run directly from File Explorer or a terminal. Run `lab/Lab.cmd` commands from the repository root.

| Dependency | Pinned version |
| --- | --- |
| RimWorld | `1.5.4409` |
| HSK | [`master` at `501201033c53e758396c10df6e4ec354de327aa5`](https://github.com/HardcoreSK/Hardcore-SK/commit/501201033c53e758396c10df6e4ec354de327aa5) |
| Multiplayer | [`v0.10.7`](https://github.com/rwmt/Multiplayer/releases/tag/v0.10.7) at `27c0912007e3ce545174cf972919922a671d2191` |

```cmd
lab\Lab.cmd Fetch
lab\Lab.cmd Build
lab\Lab.cmd Prepare -Profile HSK -Run menu
```

`Fetch` downloads the pinned archives. `Build` applies the Multiplayer overrides and compiles the client. `Prepare` copies the installed game and deploys the mod files in `.lab/r/HSK-menu/`. Its default game path is `C:\Program Files (x86)\Steam\steamapps\common\RimWorld`. Use `-GameRoot` for another installation or `-HskRoot` for another HSK checkout containing `Mods`, `Config`, and `ModsConfig.xml`.

Use a new `-Run` name for each experiment. `Prepare` requires an unused run directory, so earlier saves and logs remain available for comparison.

## Build a GitHub release

```cmd
lab\Build-Release.cmd 0.1.0-alpha.1
```

The ZIP in `.lab/releases/` contains the built mod, the pinned co-op profile settings, and a [short installation guide](lab/release/INSTALL.md) for RimWorld **1.5.4409**. Players install the pinned HSK separately.

### Publish a GitHub release

Install [GitHub CLI](https://cli.github.com/), run `gh auth login`, and push the release commit to GitHub before publishing.

```cmd
lab\Publish-Release.cmd 0.1.0-alpha.1 --dry-run
lab\Publish-Release.cmd 0.1.0-alpha.1
```

The preview prints the repository, target commit, asset, and release description. Publishing uploads the existing ZIP to the matching tag. Versions with a suffix such as `-alpha.1` are marked as prereleases. Add short notes for each version in `lab/release/notes/v<VERSION>.md`. The publisher appends the installation guide from that version's ZIP.

## Keep saves between runs

Each run and role has its own save directory. Use the same run name and role to continue an existing save. Single-player saves are under `Host/Saves` and Multiplayer saves are under `Host/MpReplays`. Open a single-player save through **Load game** or use the **Host** tab in the **Multiplayer** browser to resume a Multiplayer save.

To start a new run with copies of the saves and replays from an earlier run of the same profile, pass `-SavesFromRun` during preparation. Each role gets only its own files.

```cmd
lab\Lab.cmd Prepare -Profile HSK -Run menu-next -SavesFromRun menu
```

## Fetch current upstream sources

Double-click `lab/Fetch-Latest.cmd` or run `.\lab\Fetch-Latest.cmd --no-pause` from the repository root. It clones HSK `master` into `.lab/latest/Hardcore-SK` and Multiplayer `dev` into `.lab/latest/Multiplayer`, including submodules. Subsequent runs fast-forward clean checkouts and report the commit and path for each. Treat these checkouts as reference copies for investigating current upstream code. The pinned build and deployment workflow reads the separately downloaded archives.

## Review and develop overrides

| Repository path | Purpose |
| --- | --- |
| `lab/Lab.cmd` and `lab/tools/HskLab/` | Dependency pins, build and profile preparation, Quicktest, and log collection |
| `lab/overrides/multiplayer/files/Source/` | New C# files and tests copied to the same paths in the pinned Multiplayer source |
| `lab/overrides/multiplayer/*.patch` | Edits to existing Multiplayer files, applied in filename order before new files are copied |
| `lab/overrides/hsk/Mods/<mod-folder>/` | File replacements over an installed HSK mod. Match the upstream folder name. |
| `lab/overrides/hsk/Config/` | Config file replacements. `Prepare` generates the active mod list and local Multiplayer settings. |

The menu override makes Multiplayer's Harmony prefixes run before RimThemesLite draws the main and pause menus.

```cmd
lab\Lab.cmd Review
lab\Lab.cmd Build
lab\Lab.cmd Prepare -Profile HSK -Run menu-next
```

`Review` applies the overrides, runs `git diff --check`, and prints the diff and the path to the prepared source. `Build` reuses compiler output in `.lab/mp-work/` and copies only changed source overrides into that workspace. A patch change or `Build -Clean` recreates the workspace from the pinned source. A successful build records the pinned commit and override fingerprint in `.lab/mp-build.json` and stores the deployable files in `.lab/builds/`.

After editing an in-game scenario, run the following against an existing Quicktest profile while RimWorld is closed. `Deploy` updates the Multiplayer assemblies and their manifest entries. The regular `--test-all` launcher still runs the offline checks and the full in-game suite.

```bat
lab\Lab.cmd Build
lab\Test-HSK.cmd multiplayer
lab\Lab.cmd Deploy -Profile HSK -Run quicktest
```

Edit new C# files directly under `lab/overrides/multiplayer/files/`. Match the path they should have in the Multiplayer source tree. An overlay file must have a new path. The build rejects a collision with a file from upstream or a patch.

For an edit to an existing upstream file, run `Edit` and change the file in the printed source directory. Leave your changes unstaged, then run `ExportPatch` with the printed ID and the next available patch name. Git generates the diff against the source as prepared by `Edit`, including the earlier overrides.

```cmd
lab\Lab.cmd Edit
lab\Lab.cmd ExportPatch -EditId PRINTED_ID -PatchName 0028-my-fix.patch
```

If the edit adds C# files, place them under `lab/overrides/multiplayer/files/` after exporting the upstream edits. Keep edits to existing files in the generated patch. Run `Review` to inspect the combined result.

Keep changes in tracked tools or `lab/overrides/`. Use English for Markdown and code comments. Inspect the pinned source when writing a fix, and use the latest checkouts to check how upstream has changed. When upgrading a dependency, update its pins and archive checks in `lab/tools/HskLab/LabCommands.cs`, then review, build, and prepare a fresh run.

## Run and add regression tests

Double-click `lab/Test-HSK.cmd` or run `.\lab\Test-HSK.cmd --no-pause` from a terminal. It runs the NUnit project under `lab/tests/` without starting RimWorld or requiring a prepared profile. The tests exercise the actual Quicktest launcher with a simulated host and client, check both window profiles, and verify the exit codes from the log check.

Add an automated regression test with every fix. Make it fail on the old behavior and pass with the fix. Put lab tests in `lab/tests/`. Put Multiplayer test files under `lab/overrides/multiplayer/files/Source/Tests/` and run them with `.\lab\Test-HSK.cmd multiplayer` after building. When a desync depends on game simulation, capture the smallest reproducible scenario and document the in-game steps alongside the automated assertions.

After a manual Quicktest, close both instances and run `.\lab\Test-HSK.cmd quicktest`. It returns `0` after the client connects and loads the game, `1` for a recorded desync, a join mismatch, or a Multiplayer startup patch failure on either peer, and `2` if it cannot verify the connection and load. Run it before another launch replaces the logs.

### In-game desync smoke suite

Start Quicktest and wait for the client to join. Open the same map in both windows. On a disposable test map, use **Debug actions → HSK Multiplayer Lab → Place command test fixtures** and click clear ground to place a KPV turret and an HSK wreck. You can save that map for repeat runs. With developer mode enabled and god mode off on both peers, select **Run all desync tests** once in the host window.

For the Pick Up And Haul checks, pause before using **Place hauling test fixture** in the same debug menu. Click open ground with five clear cells to the west. This places a colonist, a steel slag chunk, and a one-cell stockpile. Save the paused map before running the suite and reload that save for each repeat so the chunk starts outside the stockpile.

Quicktest pauses the map for the command checks. The two players take turns issuing CE mode changes, wreck designations, and the item forbid toggle. The second player orders the hauling fixture pawn to use Pick Up And Haul. The suite checks the command replay, the forced job, and both reservations before resuming. A failure during the command phase keeps the paused checkpoint available for inspection. The live phase samples the map after 60 ticks and allows up to 600 map ticks for the hauling pawn to collect the same chunk in inventory and unload it into the fixture stockpile. Quicktest then restores the original speed.

Each peer writes `HSK_SMOKE` lines to its `Player.log` under `.lab/r/HSK-quicktest/Host/` or `.lab/r/HSK-quicktest/Client/`. The lines share a run ID and contain the test plan, each result, and the final pass, fail, and skip counts. Command results carry the actor, target ID, scheduled tick, resulting state, and RNG and ID counters. Look for `inventory-haul-command` and `inventory-haul-delivery` to check the two hauling stages. A check reports `SKIP` when its fixture is absent.

For an optional combined comparison, run `.\lab\Test-HSK.cmd smoke` before starting another session. Exit code `0` means the completed checks agree, `1` means a failed check or a peer mismatch, and `2` means the run is incomplete.

The suite compares pawn jobs and targets, building and wreck state, and CE turret fire mode. It also repeats the drug policy query with fixed seeds to check for cache-history differences. The final sample compares map RNG, thing and job ID counters, and map state after live simulation ticks. Use a saved test map with the required fixtures to exercise those checks on every run.

See the [in-game command regression plan](COMMAND-TEST-PLAN.md) for the inventory, fixture, and coverage milestones.

Quicktest automatically captures the runtime command registry and observed controls in each peer's `HSK-CommandInventory.log`. The player log links the capture and retains the smoke results. Run `.\lab\Audit-Rng.cmd .lab\r\HSK-quicktest --commands` to generate the command inventory and package coverage reports. The [inventory workflow](COMMAND-TEST-PLAN.md#build-the-command-inventory) lists the audit refresh and manual capture steps.

Quicktest creates join points when a player joins and pauses after a desync. If the affected player chooses to resync, the server waits for a checkpoint created after the reported desync before sending the world. The host saves and reloads once if it needs to make that checkpoint. Simultaneous requests share the same checkpoint.

### Spawn a test battle

Open **Debug actions → HSK Multiplayer Lab → Spawn test battle (5 vs 5)** and click clear ground on the map. This places five drafted player pawns to the west and five humanoids from an existing hostile faction to the east. Each pawn uses a random eligible kind and the game's weapon generation. Combat Extended weapons receive a loaded magazine where applicable and matching spare ammunition. Unpause to start the fight. Multiplayer replays the placement for all peers and writes an `HSK_BATTLE` fingerprint to each player log.

RimWorld's **Battle Royale** actions run an automated benchmark on separate arena maps and require about 30 percent planet coverage.

The lab build uses protocol `4901` for its registry handshake. Use the same build on every peer. A registration mismatch stops the join before the world transfer. Each peer's `Player.log` records the command and serializer hashes and whether required compatibility registrations succeeded.

## Check a prepared profile before launching

```cmd
.\lab\Audit-Rng.cmd ".lab\r\HSK-quicktest" --preflight
```

Preflight reads XML and managed assembly metadata without starting RimWorld. It records `preflight.tsv` beside the run manifest. An error returns exit code `1` and covers mismatched load order, missing or duplicate packages, changed prepared binaries, and known Harmony or CE method signatures. Review rows identify differences in mod configs, duplicate assembly identities, and references that were absent from the profile scan. Some assemblies are loaded by Unity or by mods at runtime. Run the RNG and determinism audit below to find gameplay paths involving RNG, caches, IDs, and unsynchronized UI writes.

## Audit random calls in mod DLLs

From the repository root, run the audit against the prepared Quicktest profile or pass another prepared run directory.

```cmd
.\lab\Audit-Rng.cmd
.\lab\Audit-Rng.cmd ".lab\r\HSK-menu"
.\lab\Audit-Rng.cmd ".lab\r\HSK-quicktest" --all
.\lab\Audit-Rng.cmd ".lab\r\HSK-quicktest" --catalog
.\lab\Audit-CoreSK-Rng.cmd > .lab\core-sk-rng-audit.tsv
.\lab\Audit-Rng.cmd "C:\path\to\AnotherMod.dll" --all
```

A profile audit saves `rng-audit.tsv` and `determinism-audit.tsv` in the prepared run directory. It reads the host's active package IDs and follows the selected version and conditional folders in `LoadFolders.xml`. It scans deployed managed IL and follows statically resolved calls across the included assemblies. A single-DLL audit prints RNG results to standard output. The RNG report defaults to visual and audio candidates. Add `--all` to include gameplay RNG. The profile's determinism report checks all active mod assemblies with either flag.

Filter the determinism report by **Command reconstruction** for concrete designators requiring constructor arguments. **Command ownership** lists sync parameters with both an integer-ID lookup and a potential alternate owner. The evidence column includes available peer registration evidence. **Visual simulation input** follows draw positions, camera state and other recognized local inputs through up to four helper calls to shared operations such as spawning filth or issuing a job. Review the cited IL location against the active Multiplayer patches. An existing serializer or runtime patch can already cover a candidate.

Use `--catalog` to scan the optional and excluded packages in the HSK checkout recorded in the run manifest. This mode also checks supplemental DLLs under `Plugins` and `AssembliesCompat`, including RocketMan's Soyuz and the bundled CE bridge. It writes `catalog-audit.tsv`, `catalog-rng-audit.tsv`, and `catalog-determinism-audit.tsv` beside the active profile reports. Catalog packages are analyzed separately and remain inactive. A package with zero DLLs remains visible in the inventory.

The profile report puts paths with local conditions, short call chains, and no visible RNG scope first. Use the package, assembly, and call chain to locate the code. The `Push/Pop on path` column reports the presence of both calls in a method along the path. Verify the scope on all exits before relying on it. The scanner follows declared call targets. Harmony patches applied at runtime, reflective dispatch, and virtual overrides can require separate inspection. Review each candidate for changes to simulation state.

The Core_SK pass verified a shared smoke path used by pods, wrecks, reactors, and turbines. The compatibility patch also isolates RNG for the Black Lotus smoke, terraformer flash, and verified shield feedback and pawn rendering methods. Tornado draw entry points already use an RNG scope. Aquaculture uses `GenSpawn.Spawn` for fish motes, and several sound-tagged candidates also run explosions or product generation. Those routes require a separate simulation-state check.

The same scope now covers the battery and missing-robot motes in Misc Robots and the smoke trail in HSK's Combat Extended integration. Those helpers use random values only for visual effects. The Misc Robots motes use the vanilla Mote category, which does not allocate a gameplay thing ID.

### Read the determinism report

| Category | Evidence reported |
| --- | --- |
| Local cache | A cache field is read in a method with a lookup or conditional branch. The report includes the field type and whether it is static or instance storage. |
| Shared ID | A known job, thing, or ID allocation is dropped, overwritten, or followed by a normal return before its stored result is read. The report gives the allocation and discard offsets. A thing allocation's use of a shared ID can also depend on its definition at runtime. |
| Command sync | A UI callback reaches a gameplay mutation, a gameplay override handles a command, or a method declares a sync attribute. This includes writes to fields passed to Scribe and direct clears of saved collections, including through simple getters. The audit looks for resolvable Multiplayer registration calls and points to the registration site when it finds one. |
| Pawn definition write | A mod writes a pawn-kind field or a faction field used by pawn generation. The report names a nearby shared definition source when it finds one. |
| Pawn RNG dependency | A path reads a field flagged by the definition-write scan and can reach RNG, including reads in selection callbacks and vanilla consumers. |
| Pawn generation entry | A starter, raid, or recruit path reaches pawn generation or faction group generation. |
| Pawn local map dependency / Pawn presentation RNG | A pawn or incident path pairs the viewed map with random decisions or a roster change, or calls a visual effect with both a local visibility check and a random draw. |
| Job decision input | A method creates a job and reads a cache or the local god-mode flag, either directly or through a helper. |
| Local simulation input | A pawn or job path reads a frame counter or the current game speed. Review whether that value affects job choice, storage selection, or RNG use. |
| Work eligibility RNG | A work-giver method can reach RNG even when a caller only probes whether work is available. |
| Shared job context | A job, stance, or forbid check reads a static pawn or guard flag. The report locates a write or a Harmony transpiler binding to review for leaks between actors and calls. |

Filter for `Review` to see candidates for inspection. Use the package ID, method token, and IL offset to locate each case. `Registration evidence` means the audit found a static registration path. To verify actual execution and compare what happened on both peers, use a multiplayer trace. Runtime patches can change the original method, cache lifetimes can depend on game state, and reflective or dynamically generated commands can require manual inspection.

Use `--all` to include gameplay RNG paths such as the Assorted Tweaks ingredient rewrite.

## Diagnose and verify a run

| Profile | What to check |
| --- | --- |
| HSK | HSK with Multiplayer. The host and client exclude RocketMan because its Soyuz plugin uses the local camera to decide when pawns tick. Start it with `.\Start-HSK.cmd host menu`. |
| Solo | The same HSK run with Multiplayer inactive. Start it with `.\Start-HSK.cmd solo menu` to compare a startup failure. |
| Control | RimWorld, installed DLC, Harmony, Prepatcher, and the official Multiplayer release. Use `-UseBuiltMultiplayer` during preparation to compare the local build. |

```cmd
lab\Lab.cmd Prepare -Profile Control -Run smoke
lab\Lab.cmd Start -Profile Control -Run smoke -Role Host
```

For a manual co-op check, first verify that the main menu shows **Multiplayer** and the pause menu shows **Host**. Join the same colony from a second client and issue an order from each side. Then check equipment and ammunition, combat, saving, and reconnecting. Add caravans and a second settlement once the one-settlement scenario works.

For a startup failure or missing menu, inspect the run's `manifest.json`, `Host/Config/ModsConfig.xml`, and `Host/Player.log`. Check for the `Multiplayer version` log line and compare the Solo or Control log when available. The manifest records the prepared load order and the deployed Multiplayer DLL hash. Compare the host and client copies of `Config/ModsConfig.xml` to check their current load order. For a desync, note the last action and collect logs before restarting either client.

```cmd
lab\Lab.cmd Collect -Profile HSK -Run menu
```

The command prints the report directory. It contains the manifest, available player logs and mod lists, and the latest available desync report, replay, and save for each role.

For a desync during loading or reconnecting, reproduce it with Multiplayer debug mode enabled on the host. Quicktest enables it automatically. Open the newest `Desync-*.zip` and look for **Before the first map tick after load** in `local_traces.txt` and `host_traces.txt`. Compare the same map and tick on each side. Each tick list has separate membership and order fingerprints, and the pawn rows include positions, jobs, path state, and movement costs. The section is present when the desynced interval contains a load tick and that player's trace is available. Keep both `Player.log` files with the archive.

For a Combat Extended turret desync, compare **Combat Extended turret state before decisions** in the client and host traces. Match the turret ID, map tick, and phase, starting before the first differing RNG trace. The rows include current and forced targets, operator, warmup, cooldown, ammo, reload state, RNG, and turret-top rotation and idle timers. The `BeforeBurstShot` and `AfterBurstShot` rows include the verb state, fire mode, remaining shots, next-shot timer, and callback presence. For a manual KPV reproduction, man the turret, change its fire mode from the client, fire a burst, and repeat after reconnecting.

The lab registers Combat Extended gameplay commands for turrets, ammo, autoloaders, and loadouts. It also synchronizes fire arcs, CIWS target filters, world artillery orders, and weapon attachment edits. Check visible changes on both peers, especially when issuing a command from the client and after a reconnect.

For the loot regression, open a container that spawns food. Multiplayer skips the optional Assorted Tweaks ingredient rewrite on spawn and during reload, so the spawned items keep their existing ingredients.

For an ordered-job desync, compare **Ordered job conditions** in both traces. Match the pawn, job, and targets and find the first condition with a different result. Building orders also record the pawn and building factions and god mode. Multiplayer allows deconstruction of the two HSK wrecks whose defs permit salvage. Job checks use the live forbidden state, and Pick Up And Haul allocates an unload job only when it needs one for a reservation or queue action.

If a Quicktest window stops responding, leave it open for about 12 seconds. The Windows Quicktest monitor writes up to three samples to `Host/Quicktest-Hang.log` and `Client/Quicktest-Hang.log` within the run directory. It records the last sync tick, the main thread's instruction address, and the Mono method names it can resolve. Frame-pointer addresses after the current instruction are possible callers. `Collect` includes the files with the player logs.

## Local file reference

| Path | Contents |
| --- | --- |
| `.lab/downloads/` | Pinned ZIP archives |
| `.lab/hsk-source/Hardcore-SK-<commit>/` | Pinned HSK files, including `Mods` and `Config` |
| `.lab/mp-source/Multiplayer-<commit>/Source/Multiplayer.sln` | Pinned Multiplayer solution |
| `.lab/mp-release/Multiplayer/` | Official Multiplayer release files |
| `.lab/mp-work/` | Incremental Multiplayer build and test workspace |
| `.lab/builds/` | Successful Multiplayer outputs and temporary review and edit copies |
| `.lab/r/<profile>-<run>/` | Deployed game, manifest, separate player directories, and collected reports |
