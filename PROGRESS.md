# HSK Multiplayer work log

Updated 2026-12-04. See the [README](README.md) for launch commands, dependency pins, and milestone criteria.

## Current state

- Quicktest starts the host and client in parallel, joins automatically, and has supported a manual play session before intermittent desyncs. The stable-join milestone still requires three fresh successful sessions.
- The Core_SK override isolates RNG in verified presentation methods, including `SK_Motes.ThrowSmoke`. The deployed Quicktest build used for the reports below includes that override.
- The profile audit scans the prepared host's active mods. The Quicktest baseline covered 148 active packages and 209 mod DLLs and produced 57,780 candidate paths. The report is at `.lab/r/HSK-quicktest/rng-audit.tsv` after running `lab\Audit-Rng.cmd` from the repository root. Candidate rows require review before patching.
- The same profile audit writes `determinism-audit.tsv` for cache reads, unused shared ID allocations, and command registration evidence. The Quicktest baseline produced 757 review candidates and 139 command rows with registration evidence. It detects Performance Optimizer's forbidden cache and the speculative Pick Up And Haul job allocation. Combat Extended's forced attack has registration evidence with the lab adapter and appears as a review candidate when its DLL is inspected on its own.
- Performance Optimizer's door prefix can skip invalidating the reachability cache for up to 60 ticks by default. The prefix was present in the Desync-20 patch list, and the report does not establish that it contributed to the desync. The audit also found discarded compost and shipwreck allocations in Core_SK.
- The shared RNG scope now also covers Misc Robots' `ThrowBatteryXYZ` and `ThrowNoRobotSign` and HSK's `ThrowSmokeForRocketsandMortars` for Combat Extended. Review confirmed that the random values produce visual effects and that the Misc Robots mote defs do not allocate gameplay thing IDs.
- Combat Extended turret diagnostics record state before the turret tick, target selection, and burst. Quicktest also records the fire mode, verb state, remaining shots, next-shot timer, and callback presence before and after each CE turret shot. The failing sync interval appears in both players' desync traces.
- The December 4 playtest reported that assigning a pawn to the turret succeeded. It later recorded Desync-21 while ordering deconstruction and Desync-22 during a KPV burst after rejoining.
- The revised CE bridge, wreck salvage rule, and expanded traces are deployed to the existing Quicktest profile. All 44 focused Multiplayer tests passed on .NET 6. The startup registration and the two gameplay scenarios still need in-game verification.
- Keep `.lab/` at the repository root. It holds the prepared profiles, saves, logs, and upstream checkouts. Use the two root launchers for manual sessions.
- The profile audit and all 20 lab tests passed on December 4 without starting RimWorld. The lab tests ran directly through NUnit because VSTest timed out connecting to its test host in the Codex sandbox.

## Combat Extended audit

The Quicktest baseline flagged 73 command paths and 27 cache paths. It separately showed registration evidence for three previously patched turret commands. The installed CE package ships its compatibility DLL outside the loaded assembly directories. The December 4 playtest showed that loading this DLL directly fails because its `IModPart` interface is missing from the HSK loader. The lab now registers CE commands and all five serializers directly against classes in the active CE assembly. Loadout references use the loadout ID, and slot references use that ID and the slot index. Ammo and fire-mode components resolve through their owning gun, turret, or autoloader. The three annotated medicine queries stay on the local calculation path because their results are required immediately.

The adapter also synchronizes fire arc settings, CIWS target filters, world artillery orders, weapon and loadout attachment edits, and autoloader controls. The equipment stat cache can conflate weapons with different materials or attachments and can return an old value after weapon changes. Multiplayer and multiplayer reload now compute the live value. A further review found render and UI caches, inactive optional-mod code, references to vanilla map caches, and trajectory calculations driven by the projectile and tick. Tactical target history still needs combat evidence before changing its behavior. The audit can continue to flag CE attributes because their registration is resolved at runtime.

Use Quicktest to verify ammo switching and unloads, autoloader controls, forced attack and hold fire, fire arc and CIWS settings, an artillery order, and attachment edits. Issue controls from the client and confirm the result on the host. Repeat the combat and equipment checks after saving and reconnecting.

The follow-up review found local-only loadout attachment clearing and parent selection. Both now replay as Multiplayer commands. Slot edits use the slot's owning loadout. Parent changes are validated when they replay to avoid cycles from concurrent edits. Removing a loadout also succeeds on peers with the editor closed. The CE configuration files from the recorded run match byte for byte.

The profile audit now follows dialog draw callbacks to saved-field writes and direct saved-collection clears. This catches the CE loadout paths and also points to Core_SK Stargate controls. Stargate ejects and recalls occupants using a file in each process's save data folder. A Stargate adapter needs synchronized commands for its power and staging controls and a shared transfer outcome for the file-backed actions. Replaying the existing file operations on each peer would still depend on local file contents.

The updated Quicktest build passed 49 focused Multiplayer tests and six determinism audit tests without launching RimWorld. The new profile scan reported 161 rows with evidence of saved-state writes or clears across 148 active packages. Verify the registered CE commands and the client-side loadout actions in the next manual session.

The next manual run registered 51 CE commands and five workers on both peers. The player switched the turret fire mode without a desync.

## Latest desync evidence

Reports are from the December 4 Quicktest runs in `.lab/r/HSK-quicktest/Client/MpDesyncs/`. Archive identifiers may be reused by future runs.

### Full colony test and short reloads

The full setup produced Desync-26 through Desync-35. The server's default desync handler requests a join point, which runs `SaveAndReload` on the host as part of a long event. The repeated asset unloads are consistent with that recovery path. Quicktest now creates automatic join points on connection only. It can still pause on desync and create a recovery point on demand.

The command registry dump reached Unity's message limit on both peers. The client recorded early smoke passes, including a `PASS` for the chance-based drug policy, then lost the final result block. Registry rows now go to `HSK-CommandInventory.log`, linked by a session marker in `Player.log`. The client startup log also isolated the remaining false warning to the RimWorld version field despite both engines logging `1.5.4409 rev1120`. The handshake and dialog now use the revision-qualified version string.

| Report | First evidenced divergence | Action |
| --- | --- | --- |
| Desync-26 | At sync tick 10093, **Make colony (full)** generated pawns and their relations. The RNG was still equal when the pawn tech-hediff branch began to differ. | Capture pawn generation inputs and tech-hediff choices on both peers. Use a saved fixture for later regression runs. |
| Desync-27 through Desync-30 | At ticks 16079, 17036, 18192, and 23619, the host created germ filth and allocated a thing ID while the client continued ticking pawns. Both the germ-drop and infection paths in Communicable Diseases construct unseeded `System.Random` instances. | Seed both decisions from the shared simulation RNG in multiplayer and during reload. Prioritize unseeded constructors on gameplay paths in the audit. |
| Desync-31 | At tick 26067, the host began Skynet corpse reanimation and allocated a letter ID while the client continued with turret targeting. The corpse tick and reanimation incident choose the locally viewed map. | Use the corpse's owning map in the tick and the explicit incident map in reanimation. Review the related explosion fallback and record map context when reanimation branches. |
| Desync-32 | At tick 31610, the host created raid loot while the client split a stack to distribute raid loot. Both traces still had the same RNG at the first differing allocation. | Compare the generated loot, recipients, and allocation order for the same debug raid setup. |
| Desync-33 | At tick 34494, the peers entered RNG calls for different pawns in the same map tick. | Compare pawn tick order and carried contents around the preceding recovery point. |
| Desync-34 and Desync-35 | At ticks 42407 and 44386, one peer created a viewport-dependent Flecker effect while the other continued simulation with the same RNG state. | Isolate the confirmed smoke leaf from gameplay RNG. Keep the surrounding tick and its room or reachability queries on their existing path. Retest with different maps or views on each peer. |

This build is deployed to Quicktest. All 88 focused Multiplayer tests and three inventory tests passed. Profile preflight reported zero errors. The capture from this playtest contains 878 client registrations. The game's log cap cut off the host's registry before its closing record.

### Reports through Desync-23

| Report | First differing tick | Observation |
| --- | ---: | --- |
| Desync-25 | 25345 | At map tick 9654, both peers reached trace 172 with identical RNG before `Human872` evaluated drug hauling. The host made four RNG draws inside `IsTeetotaler`. The client went straight to the next drug policy check. Performance Optimizer's installed prefix can return a locally cached answer and skip that evaluation. |
| Desync-24 | 19426 | At map tick 4931, both peers matched through trace 184. While `Alien_Orassan870` resolved a social interaction, the client reached four RNG draws through `IsTeetotaler`, a chance-based ideology precept, and the situational thought path. The host proceeded to the shared log allocation. The same cache can change whether this check runs. Hospitality appears on both peers' stacks. |
| Desync-23 | 1101 | Both peers replayed `Deconstruct#113` on `ShipWreckLanded#16129`. The host had faction 36 for the wreck and the client had no faction, with god mode off on both peers. The client failed the first deconstruction condition and looked for a different job before any loot spawned. The old salvage patch failed to install on both peers because the pinned `Building.DeconstructibleBy` returns `bool`. The patch now binds that signature, and its regression test installs the production Harmony patch. |
| Desync-21 | 2369 | Pawn 482 received `Deconstruct` for `ShipWreckLanded#23844` on both peers. The first job condition, `Building.DeconstructibleBy`, passed on the host and failed on the client. The archive lacks faction and god-mode values. Multiplayer now allows the two unclaimable HSK wreck defs to be salvaged when their def permits deconstruction. New traces record faction and god mode on building job orders. |
| Desync-22 | 5057 | Both peers fired the same KPV shot with matching RNG and turret state. On tick 5058 the host had 21 cooldown ticks and the client had zero. The client fired again six ticks after the shared shot. The player confirmed changing fire mode on the client. With the command bridge failing at startup on both peers, that action could change the client's burst length alone. The archive lacks the verb's shot counter. |
| Desync-17 | 2192 | Both peers entered the ordered job with the same RNG state. The client ended the new job in `CheckCurrentToilEndOrFail` and ran a new job search. Pick Up And Haul spent an ID before checking whether unloading was needed. The archive lacks the job definition and the end condition that fired. |
| Desync-18 | 2410 | Both peers reached `SK.CompLoot.SpawnLoot` after deconstruction. Assorted Tweaks then took different ingredient-generation branches. The installed hook uses `UnityEngine.Random.Range` for an ingredient choice and can allocate thing IDs while making temporary meat objects. |
| Desync-19 | 4749 | The host had forced target 687 and 90 warmup ticks while the client had neither. Ammo, operator, rotation, and map RNG agreed before this tick. |
| Desync-20 | 6607 | The same turret diverged in the opposite direction. The client had forced target 3406 and 90 warmup ticks. The host had neither. |

The CE build tags its turret controls with a CE-specific attribute. Multiplayer 0.10.7 scans its own API attribute and registers only the vanilla turret override. The lab now registers the CE methods explicitly. The lab disables Assorted Tweaks' spawn-time ingredient rewrite during multiplayer and multiplayer reload. Its original behavior remains available in single-player.

The default profile audit omitted the Assorted Tweaks branch because it is gameplay code. A focused `--all` scan reports the Unity RNG call. The profile audit also contained CE target-search paths, but the missing command registration was visible only after comparing forced target state on both peers.

The December 4 join warning showed matching game version, mod list, and file hashes. The remaining config difference was a client-only RimThemesLite settings file. Its saved settings cover presentation. Multiplayer now excludes that package from join config export and comparison, including when an older host sends the file. Other configs stay subject to the existing checks. The Quicktest log check reports both join mismatches and Multiplayer Harmony startup failures.

The join and salvage fixes are deployed to Quicktest. The production build passed, along with 55 focused Multiplayer tests and eight Quicktest log checks. The archive establishes the faction difference at command replay. To trace its origin, compare building factions and container contents at world snapshot creation, immediately after loading, and before designation. Review landed and airborne HSK wrecks together. `ShipWreckFlying.SpawnSetup` rerolls its landing timer and recreates its landing object even when reloading, which warrants a separate save-and-reconnect regression.

The ordered-job compatibility fixes bypass Performance Optimizer's `IsForbidden` cache in multiplayer and defer Pick Up And Haul's unload job allocation until the job is needed for a reservation or queue action. The cache can disagree between peers, and it was active on the recorded job-check path. The original archive cannot establish whether a stale forbidden result caused that specific job to end. Future Quicktest archives include the ordered job, its targets, and each evaluated end condition with its result.

### Earlier reports

| Report | First differing tick | Observation |
| --- | ---: | --- |
| Desync-13 | 3607 | Both peers entered the same synchronized ordered-job method with matching RNG state. Only the host reached the Pick Up And Haul inventory check and allocated a job ID after the new job started and its first toil ended or failed. |
| Desync-14 | 4125 | The same ordered-job path diverged in the opposite direction. Only the client reached the additional unload check. Pick Up And Haul allocates the job before checking whether to enqueue it. Capture which job and toil first end or fail before attributing the divergence to that allocation. |
| Desync-15 | 5878 | A different KPV instance, `Turret_KPV34803`, repeated the target search on the client versus the turret-top update on the host. The RNG state was identical at the first differing trace. |
| Desync-16 | 7023 | After matching traces through the rhino health tick, the client traced an update for the same KPV while the host's next traced call applied plant damage. The host was already two RNG draws ahead at that recorded call. This archive alone does not establish where those draws occurred. |

| Report | First differing tick | Observation |
| --- | ---: | --- |
| Desync-09 | 18741 | Anomaly monolith migration spent an extra RNG draw on the host in `LargeBuildingCellFinder.TryFindCell`. Check the candidate lists and the shared per-tick cache. |
| Desync-10 | 19225 | Both peers accepted the same ordered job. The client then searched for a new job and Pick Up And Haul created an unload job. Find the first difference in job termination. |
| Desync-11 | 22866 | The client searched for a target for `Turret_KPV39120`. The host trace showed the turret-top update at that point. |
| Desync-12 | 24406 | The same turret fired a projectile on the client while the host trace showed the turret-top update. Both turret reports started with matching RNG state at the first differing traced call. |

### Drug policy cache and in-game regression coverage

Multiplayer bypasses Performance Optimizer's `IsTeetotaler` cache reads and writes during play and reload. AI drug hauling and social checks now evaluate the same underlying query regardless of local cache history. The regression installs both production Harmony hooks and exercises opposite cache histories. Keep the original RNG draws in the simulation so the policy result still drives the game normally.

The **HSK Multiplayer Lab** debug action replays the smoke suite on both peers at the same sync tick. The report compares pawn jobs and targets, construction state, wreck eligibility, CE fire mode, repeatable drug-policy RNG queries, and map state after 60 ticks. The next audit rule should flag Harmony prefixes that can skip a gameplay query calling RNG based on local cache state. Extend the game suite with saved fixtures that drive client-issued haul, turret, and container commands and check the same state after reconnecting.

The production build is deployed to Quicktest. All 70 focused Multiplayer tests and six smoke log comparisons passed. Profile preflight found zero errors across 148 active packages and 209 mod DLLs. The playtest that produced Desync-24 and Desync-25 also recorded the same command and serializer registry hashes on both peers.

The **Run all desync tests** button runs every registered lab check and reports the test plan, per-check results, and final totals in both `Player.log` files under a shared run ID. Quicktest can advance a paused map for the live check using Multiplayer's normal time controls. Disconnecting or desyncing before the final sample records the interruption under the same run ID. The log comparator reads the plan emitted by the game, so future checks are picked up automatically.

The updated build is deployed to Quicktest. All 11 tests for smoke log comparison passed, and profile preflight reported zero errors.

The December 4 in-game run `2759/0` completed on both peers with five matching passes and one skip. Pawn jobs and targets, buildings, HSK wreck eligibility, and CE turret fire mode matched. At map tick 1201 the RNG state, thing and job ID counters, and map fingerprints also matched. The drug policy check reported `no-chance-precept`, so this run provides no gameplay evidence for the Desync-24 and Desync-25 fix. The session logged no desync, and the latest archive still predates the run. The client showed the join warning despite matching versions, mod files, configs, and runtime registry fingerprints, then loaded the map successfully.

The join gate and warning now use the same comparison. The gate checks normalized relative paths and hashes within the agreed mod list and applies the local-config exclusions on both sides of the comparison. The log reports the RimWorld and Multiplayer version results separately, along with definitions, files, and configs. The build is deployed to Quicktest. All 75 focused Multiplayer tests passed, including five join file comparisons, and profile preflight reported zero errors. Repeat a fresh Quicktest join to confirm the warning is gone.

The [command regression plan](COMMAND-TEST-PLAN.md) starts with 488 static command rows across 44 packages and defines how to turn them into a measured inventory and two-peer gameplay coverage.

The first command inventory is generated under `.lab/r/HSK-quicktest/`. The package report lists all 181 packages, and the combined report has 516 static candidate entries across 51 packages. The deployed capture build records actual registrations, supported player controls, dynamic sync callbacks, and observed command replay. The report links methods by module ID and metadata token and keeps profile and gameplay verification gaps visible. Seven audit and inventory tests passed, and profile preflight reported zero errors. The next Quicktest join is the first runtime capture for this inventory. The plan records the initial fixture backlog and separate work for optional profiles.

### Two-peer command scenarios

The Quicktest build includes six command scenarios under **Run all desync tests**. CE fire mode, aim mode, target area, and hold fire use the turret's existing controls. The wreck case uses Deconstruct and Cancel while paused. The item case uses the stock forbid toggle. The two players alternate, each replay must match the expected source and target, and the report compares the resulting state, command tick, RNG and ID counters. The command phase keeps a failed run paused for inspection. The fixture debug tool places a KPV and an HSK wreck on clear ground for a repeatable test save.

The production build and all 80 focused Multiplayer tests passed, including five checks for replay tracking. The build is deployed to Quicktest and profile preflight reported zero errors. Run the suite on a shared test map to record gameplay results. The next fixtures cover forced pawn jobs, container opening with food loot, and a live turret burst before expanding to Defensive Positions and Stargate.

### Combat test fixture

**Spawn test battle (5 vs 5)** places two armed squads on the current map through Multiplayer's synchronized debug tool. It uses ordinary pawn and weapon generation, avoids generating relatives for this fixture, and prepares Combat Extended magazines and matching spare ammunition. The action requires open space on both sides of the cursor. Compare `HSK_BATTLE` lines from both peers to verify the pawn IDs, kinds, weapons, factions, and spawn cells before starting combat. RimWorld's built-in **Battle Royale** is a benchmark that queues arenas on separate maps and requires about 30 percent planet coverage.

The build is deployed to Quicktest. All 91 focused Multiplayer tests passed, including three formation-layout regressions, and profile preflight reported zero errors.

## Multiplayer network model review

The pinned Multiplayer build sequences commands on the server while every peer runs the game simulation. Direct connections deliver commands in reliable order, and a server tick boundary carries a cumulative command count. Preserve this model for co-op. The recorded turret, loot, and wreck reports point to different simulation outcomes on peers that received the same commands or to gameplay changes that bypassed command registration.

- The join handshake now compares the ordered runtime command registry, serialization workers and hooks, and indexed types used by serialization. It also rejects startup patch failures and missing required CE commands or workers, even when both peers lack the same registration. This uses protocol `4901` and requires the same lab build on each peer.
- The regression reproduced different command order with the same packet order and different frame batching. On the old dispatcher, two of three tests failed. The shared dispatcher now waits until `Timer < tickUntil` before executing a batch and preserves world-before-map order and FIFO order within each queue. It still yields and resumes a sealed batch for long events. The recorded HSK desyncs have no established link to this bug.
- `Audit-Rng.cmd <run> --preflight` checks host and client load order, duplicate and missing packages, manifest hashes, selected Harmony and CE binding signatures, duplicate managed assembly identities, unresolved assembly references, and config parity. It complements the existing RNG, cache, shared ID, and command audits. The metadata pass cannot determine which dynamically registered workers actually ran, which the handshake checks at runtime.
- Deployed the new build to the existing Quicktest profile. The production build, 64 focused Multiplayer tests, and 13 lab audit tests passed. Preflight found zero errors and 39 review rows across 148 packages and 209 DLLs. The full scan reported 969 determinism findings, including registration evidence. The upstream localhost socket fixture timed out at the connection stage with both the old and new builds. In-game handshake and rejoin verification remain pending.
- Compare read-only simulation fingerprints at join points, after load, and during play. Start with object ownership, container contents, active jobs, turret state, and shared ID counters. Compare the full RNG state. The current opinion primarily compares RNG draw counters and optional stack trace hashes, so differences can stay hidden until they alter gameplay. Include the command identity and per-peer outcome when a synchronized command throws. Run the same command trace twice from one save with different presentation conditions and with a save-and-reconnect boundary.
- Use host-resolved outcomes for features that depend on local files or other non-shared inputs, such as Stargate transfers. Keep checkpoint recovery separate from prevention. A rejoin reloads a checkpoint and replays the command history, so the same simulation difference can repeat. Test a recovery policy only after state comparisons can validate the checkpoint and replay.

## Stargate and Defensive Positions

- Defensive Positions ships a hard-coded comparison against an old Multiplayer API version. The lab uses the active API to register its five legacy commands, the saved slot selector, and the three original workers. Verify changing and clearing positions, squad edits, and repeated recall after reconnecting from both peers.
- Core SK Stargate uses synchronized controls in multiplayer. A send moves existing occupants into save-backed transit, and another charged gate of the same faction can recall them within the same session. Recall keeps occupants in transit when placement fails. Each successful transfer uses one charge. The cross-save file path remains available in single-player. Test staged and in-transit occupants across a save and reconnect, then repeat the wreck scenario.
- RocketMan remains excluded. Beyond Soyuz's camera-dependent pawn ticks, the pinned Cosmodrome assembly includes live-stat and reachability caches. The catalog audit now covers RocketMan's supplemental plugin DLLs and the optional HSK packages that the active profile scan omits.
- The updated Quicktest build passed 67 focused Multiplayer tests and 14 lab audit tests without launching RimWorld. The catalog found all 32 optional packages, the excluded RocketMan package, and two active packages with supplemental DLLs. It scanned 45 candidate DLLs in total. Preflight reported zero errors on the deployed profile.

## Next work

1. Review high-priority audit rows across the active profile, starting with short visual and audio paths that depend on local state. Follow calls that also affect gameplay before approving any RNG isolation.
2. Apply the shared presentation RNG scope to additional verified effects. Add a regression test for each fix that checks restoration of the simulation RNG.
3. Verify forced attack and cancellation from both peers, including after reconnecting. Repeat the container loot check with food in the loot table.
4. Verify an ordered job issued from each peer. If the same divergence recurs, use the ordered-job section in both traces to identify the first different end condition.
