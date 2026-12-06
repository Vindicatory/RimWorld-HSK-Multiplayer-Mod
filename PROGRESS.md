# HSK Multiplayer work log

Updated 2026-12-06. See the [README](README.md) for launch commands, dependency pins, and milestone criteria.

## Performance Optimizer allowlist

All 40 shipped optimization classes in the pinned HSK 1.5 assembly were reviewed. The multiplayer profile permits seasonal plant tint caching and skipping the plant sway shader update after wind simulation. It disables the other 38 classes and one legacy settings entry. The client enforces the same allowlist during optimizer startup and settings changes. It suppresses the profile-dependent overview letter and removes the optimizer's unconditional Allow Tool exception handler. The [option review](lab/PERFORMANCE-OPTIMIZER.md) records the scope and decision for each class.

Preflight verifies the reviewed DLL hash, enumerates its concrete option types from metadata, checks both peers, and writes `optimizer-audit.tsv`. The old profile failed both configuration checks. After deployment, the report showed 38 blocked assembly options and one blocked legacy setting on each peer, plus the two allowed graphics options. The Release build passed 305 Multiplayer tests and 94 lab tests. Preflight passed with zero errors and 41 review items across 148 packages and 209 DLLs.

The pinned optimizer has zero unreviewed options out of 40. The next Quicktest should verify both allowed patches at startup and repeat the manual stress test after rejoin. Direct HSK scenario coverage remains 190 of 190 implemented. Historical paired command coverage is 185 of 643, with 458 remaining.

## Desync 58 after a manual colony stress test

Run `10816-14621-21675` passed the offline checks. Both peers completed both phases with 150 passes, one failure, and eight skips each. Container loot and the host UI passed. The Pick Up And Haul order and pickup matched twice. Initially the hauler fled and the cargo ended up out of storage. After rejoin the cargo stayed in inventory and the stockpile cell lost its zone and slot group. The logs do not establish what removed the zone or what caused the hauler to flee. Quicktest now reserves a walled hauling lane away from the turret, records fleeing even if the pawn changes jobs before the deadline, and starts live turret fire after the hauling check finishes.

The peers passed tick 19832 and agreed on the later debug battle's generation state. The client archived `Desync-58.zip` after the manual stress tests. Both traces agree through entry 6209. At sync tick 23031, the next thing ID and RNG state agree, but pawn 36099 has mood 0.4969875 on the host and 0.5209875 on the client. Only the client crosses the 0.5 inspiration threshold and draws. The mood difference is already visible at tick 23017. The archive does not establish the first input that changed it. The loaded mod list shows active Performance Optimizer caches on the mood and beauty paths. Profile preparation now disables those caches and the three mental break threshold caches. Preflight checks all five settings. Desync archives now also record changed mood intervals with the cached instant mood used by the game.

Both peers also threw repeated SeedsPlease sowing errors. The pinned IL at stack offset `0x00127` dereferences a null plant map after seed consumption. The sowing toil now cancels before consuming seed when its plant target is missing, despawned, destroyed, or on a different map. The original finishing action cannot act on the stale target. The matching errors on both peers were separate from the first captured RNG divergence.

All 190 inventoried direct HSK commands have scenarios. Both phases reconfirmed 185 of 643 registered commands on both peers, leaving 458 without a historical paired pass. Next, verify the hauling lane across a checkpoint and repeat the manual colony and battle stress test past tick 23031.

The Release build passed 296 Multiplayer tests and 94 lab tests. Regressions cover stale sowing targets, the hauling interruption report, and matching but unsafe optimizer configurations. The hash-verified build and updated settings are installed in Quicktest. Preflight found zero errors and 41 review items across 148 packages and 209 DLLs.

## Desync 57 during plant deterioration after Quicktest

Run `5165-27545-24920` passed the offline checks. Both peers reported 151 passes, zero failures, and eight skips in each phase. The Open designation, forced job, and matching cargo passed before and after reconnect. The host UI, turret, hauling, and camp checks also passed. Seven CE fixture gaps and the Dubs Bad Hygiene kick fixture left the overall result incomplete. Full reports now print the pass, fail, skip, and missing counts for each phase.

The client archived `Desync-57.zip` after the completed suite. At sync tick 19832, both traces agree through entry 159. Entry 160 shows the host constructing rotting damage for `Plant_Crocus12034` inside `Plant.TickLong`. The client advances to a pawn movement draw. The next thing ID is still 60822 on both peers at that point. The archive does not capture earlier age, light, or throttle-cache values for that plant.

Both peers had Performance Optimizer's plant throttle enabled. Its prefix can skip the plant update based on a process-local last-tick dictionary, and its transpiler changes the growth, age, and deterioration interval. Multiplayer profile setup now disables all five identified simulation throttles in that assembly, plus the shared sun glow, frame work, forbid, and invisibility caches. Preflight rejects an unsafe setting even when both peers have identical configs. The new check rejected both existing configurations and passed after the updated settings were applied in Quicktest. The lab passed 92 offline tests. Preflight found zero errors and 41 review items across 148 packages and 209 DLLs.

All 190 inventoried direct HSK commands have scenarios. This run reconfirmed 185 of 643 registrations on both peers in both phases, leaving 458 without a historical paired pass. The next validation is to keep both peers running after the full suite beyond tick 19832 and check for another plant divergence. The reflection-only assembly and destroyed-reference warnings remain unattributed.

## Nearby cargo placement after Quicktest rejoin

Run `3589-15277-31443` passed its offline checks. Both peers reported 150 passes and nine skips initially, followed by 149 passes, one failure, and nine skips after rejoin. The container open command passed in both phases. Both peers logged the same failure to place its survival meal near the crate after rejoin and later logged the same placement failure for a second meal. The logs identify the rejected placement but do not identify the rule that rejected the selected cell. Camp generation, turret, hauling, wreck salvage, and the host UI check passed. No new desync archive appeared and the Performance Fish type index errors did not recur in this run.

The game's nearby placement path can stop after its preferred cell rejects the entire stack. In multiplayer this path now uses the same native search, validator, and placement logic to try up to eight alternate cells when no quantity moved. Partial placement still returns to the game's existing loop. Quicktest reserves drop space beside both cargo fixtures, marks the crate through the synchronized Open designation, and records whether the opener was incapacitated, the crate retained its contents, or the cargo became unavailable.

All 190 inventoried direct HSK commands have scenarios. The latest run confirmed 184 of 643 registrations on both peers in both phases. Historical paired coverage is 185 of 643, leaving 458 without a paired pass. The next run should verify container loot on both peers after rejoin. Seven CE cases and two Dubs Bad Hygiene cases still need usable fixtures or capabilities. The reflection-only assembly warning and destroyed-reference save warnings remain unattributed.

The Release build passed 289 Multiplayer tests and 89 lab tests. New placement regressions cover the caller's validator, partial placement, a repeated candidate, and the retry limit. The hash-verified build is installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## Desync 56 after Quicktest completion

Run `11348-10881-8780` passed offline checks. The initial phase passed 150 of 159 scenarios with one failure and eight skips. Rejoin passed 149 with zero failures and ten skips. Geological Landforms used shared read access on both peers and logged no sharing violations. Camp creation matched on both peers in both phases, as did the CE apparel reload, turret burst, and turret reload assertions. The report inferred its peer headers from the passing rejoin summaries even though the initial hauling assertion failed. The launcher now labels those headers as completion evidence and prints an overall result across both phases.

The game continued after the suite finished. Both logs then showed repeated `FishTable<Verse.Pawn, System.Int32>` failures in Performance Fish's `ThingsPrepatches.RemoveFromTypeList`, while `ListerThings.Remove` was updating regional membership for moving pawns. In `Desync-56.zip`, trace 353 agrees. Trace 354 at sync tick 22028 reaches the same movement-related draw with identical RNG and next thing ID but different pawns, 33772 and 33789. The archive does not show the first mutation that corrupted the type index. The lab now disables all six linked `ListerThings` replacements before starting the host or client, so add, remove, contains, clear, and both type query overloads use the same game implementation. The remaining Performance Fish settings are preserved.

The two turret hits after rejoin came from the fixture KPV and interrupted the Snap Out counselor. The fixture now prefers sites outside the central work area, aims away from the center when possible, and rejects a firing line with other pawns within three cells when selecting the target. The initial hauling test observed pickup, then found the item out of inventory and the destination unavailable according to the storage lookup. It records the actual zone, slot group and cargo location if that happens again. The cause of the unavailable destination remains open.

All 190 inventoried direct HSK commands have scenarios. The latest run confirmed 184 of 643 registrations. Historical paired coverage reached 185 of 643, leaving 458 without a paired pass. The next run should verify the new Performance Fish settings through a fresh startup and manual play after Quicktest, then check the firing area and the hauling outcome.

The Release build passed 285 Multiplayer tests and 89 lab tests. The regressions cover the complete Performance Fish patch group, a passing rejoin after an initial failure, outward firing direction, and separate hauling failure reasons. The build is installed in Quicktest and all six patch flags were verified in both peer profiles. Preflight found zero errors and 41 review items across 148 active packages and 209 DLLs.

## Desync 55 during camp generation

Run `1256-31148-3630` passed the offline checks and confirmed the landing gate at map tick 713. The Sidearms gizmo exception and the Workbench `OriginMap` warning did not recur. The client filed `Desync-55.zip` for a world RNG mismatch at tick 4980. Both peers matched through the synchronous Set Up Camp command at tick 4971. Camp generation selected the same tile, map ID, and dimensions, but before the next simulation tick the next thing ID was 39729 on the host and 32374 on the client. The later world-pawn and filth traces reflect state after that difference. The archive does not capture which generator first allocated different objects.

Both startup logs showed sharing violations while opening different stock Geological Landforms graphs. The TerrainGraph XML importer opened those files for read/write, even though it only parsed them. Multiplayer now patches this loader during early startup, including when Lunar loads its assembly later. The importer opens existing graphs with shared read access, allowing both Quicktest processes to read the same inputs. The next camp run should compare allocation evidence immediately after generation in both phases.

The first recovery disconnected after an outstanding client frame-time packet arrived while the server was waiting for the snapshot. The server now ignores late frame-time and keepalive telemetry in that loading state. The eventual reconnect showed a While You Are Nearby config difference, although the game version, mod list, files, and defs matched. Both files were identical after shutdown, and the original differing values are unavailable. The reflection-only assembly warning still has no requesting assembly in the log.

The final phase exposed two CE apparel reload assertions that expected the full quantity to remain on the job. Vanilla can pick up the ammunition immediately and decrement the remaining count. Both assertions now verify a new reload job for the intended apparel and recognize newly carried matching ammunition. The burst fixture also accepts nonblocking natural clutter and checks nearer firing cells when the preferred distance has no clear line. The hauling case retained its cargo in inventory while the pawn was on `Wait_MaintainPosture`. The test now records health, rest, mental state, reachability, reservations, and storage acceptance on timeout. The available logs do not establish what stopped unloading.

Known direct HSK commands still have 190 of 190 implemented scenarios. Across all 643 registrations the latest run reconfirmed 182. Historical paired coverage remains 184, leaving 459 without a paired pass. The next run should exercise camp generation with both peers loading the full graph data, then recheck the reload and turret scenarios.

The Release build passed 282 Multiplayer tests and 86 lab tests. The regressions cover overlapping landform reads, telemetry arriving during snapshot preparation, reload jobs after immediate pickup, and fallback firing distance. The hash-verified build is installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## Pawn gizmos, origin-map references, and camp setup

The latest available evidence is still run `19153-23950-29971`. Each phase passed 150 of 159 scenarios on both peers and skipped nine, with no new desync archive. The plan lists scenarios for all 190 inventoried direct HSK mod commands, including conditional ones. The runtime suite has verified 184 of 643 registrations across both peers and phases, leaving 459 without a paired pass.

Simple Sidearms builds its gizmo from the pawn supplied to the constructor, but with multiple selection history entries it assumes at least one entry is a pawn. A history containing only other selections throws from `First`. The compatibility patch preserves the selected pawn when present and falls back to the gizmo's pawn otherwise. The host stack showed this constructor being reached through Performance Optimizer's inspector cache.

Better Workbench Management checks a pawn's faction before exposing its `OriginMap` reference. During `LoadingVars` the faction can still be unresolved for a pawn in transit, so cross-reference resolution can later request an entry that was never registered. The patch reads the same reference in both loading passes, including when an older save omitted the field, and keeps the existing save format. The reflection-only assembly exception remains unattributed.

Set Up Camp validates the tile with the game's settlement rules, which exclude cells adjacent to an existing settlement. The fixture used to search only that excluded ring. It now checks successive rings in deterministic order for the nearest eligible unoccupied tile. The next full run should verify camp creation and arrival, the host pawn gizmos, and checkpoint loading. Seven CE scenarios and the Dubs Bad Hygiene kick action still need compatible fixture capabilities or a suitable profile.

The Release build passed 275 Multiplayer tests and 86 lab tests. New tests exercise the patched Sidearms constructor with mixed and building-only selection history, the two checkpoint reference passes with present and absent origin-map data, and a camp site beyond the excluded ring. The hash-verified build is installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## First passing full run after the HSK landing

Run `19153-23950-29971` passed the offline checks and both peers' two phases, each with 150 passes, zero failures, and nine skips. No new desync archive appeared. Both peers started fixture setup after landing at map tick 710 with three colonists and zero hazards. No fixture injury was logged. Worn armor reload, the Stargate checkpoint, wreck salvage, turret burst and reload, Snap Out, and the host UI probe passed. The run confirmed 184 of 643 registrations in both phases, including one first confirmation. Historical coverage is 184 of 643, leaving 459 without a paired pass.

Both phases skipped seven CE scenarios for missing CIWS target, fire arc, attachment platform, mech ammunition, or autoloader fixtures. Dubs Bad Hygiene had no building definition for the kick action. Set Up Camp lacked its caravan fixture. After rejoin, the host logged a `Sequence contains no elements` exception while building pawn gizmos through Simple Sidearms and Performance Optimizer. The stack does not identify the empty collection. Both peers also logged an `/OriginMap` load-ID warning for Burch during checkpoint loading and the existing reflection-only assembly warning. The command assertions still passed. The next review should identify the empty gizmo input and resolve the missing fixtures.

## Quicktest begins after the HSK landing

Run `32316-6188-24592` started the initial phase at map tick 2. Both peers recorded four fixture casualties around the opening impacts, including the turret operator hit by `DropPodFlying` and the crate opener hit by `ShipWreckFlying`. Placement had excluded 845 impact cells, but workers later moved during the live checks. The initial phase had 144 passes, one failure, and 14 skips. Rejoin had 147 passes, two failures, and ten skips. Both peers passed the host UI check and produced no new desync archive. The run reconfirmed 181 of 643 commands. Historical coverage remains 183 of 643, leaving 460 without a paired pass.

The HSK Crashlanded scenario configures three starting colonists and puts them into the crash cargo before the map starts. Quicktest now advances the map through this sequence before creating any fixtures. It requires at least three spawned colonists and 120 map ticks free of Core SK skyfallers and active explosions. It rechecks the count and hazards when the synchronized phase start runs on the paused map. A stalled landing ends the run with colonist and hazard counts and an incomplete result. If a desync interrupts the landing, Quicktest archives it and resumes the landing check after reconnect.

The worn armor reload test saw a fresh job for two units when one was ordered. The dropped ammunition could merge with a stack before vanilla counted its contents. Both inventory and worn apparel orders now cap the job count at the amount selected before dropping. The initial stargate scenario skipped because the passenger was not isolated. The rejoin scenario then expected cargo that had never been dispatched. The fixture reserves the full staging radius and requires a recorded dispatch before checking its checkpoint. Cargo loss after a recorded dispatch still fails the test.

The Rimatomics launch scenario passed both phases using an active building in the pinned profile. The standalone launch pad XML entry is commented out, and active definitions still expose the launch command. The Release build passed 271 Multiplayer tests and 86 lab tests. The verified build is installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs. The next paired run needs to verify that the landing gate reaches three colonists before fixture placement and that the CE and Stargate regressions pass in play.

## Quicktest fixtures and cumulative command coverage

Run `15422-12412-32074` passed the offline checks and completed both peers' phases. The initial phase recorded 125 passes, one failure, and 33 skips. Rejoin recorded 138 passes, one failure, and 20 skips. The host Bio and theme check passed. The newest archive is still `Desync-54.zip` from the earlier manual session.

The latest run confirmed 156 of 643 commands in both phases on both peers. Fourteen commands returned from the previous run, mainly CE inventory commands. Twenty-two previous passes were absent, largely because Rimatomics and Dubs Bad Hygiene fixtures were skipped. The retained reports confirm 183 of 643 commands at least once, leaving 460 with no paired pass. The last four runs first confirmed 27, 26, zero, and one commands. The report now shows the paired count, the difference from the latest comparable registry, and the historical total. Reprocessing the retained reports produced those same results, including the single first confirmation in the latest run.

Quicktest reserves room and building footprints in descending size, clears plants and filth in accepted cells, and pours concrete on natural cells where terrain needs reinforcement. Setup diagnostics distinguish unavailable definitions from rejected sites. The initial log recorded three blast-related fixture injuries, including a container opener hit by `ShipWreckFlying`. Placement now excludes the footprint of each pending Core SK skyfaller impact based on its definition sizes. Hazards that arrive after placement may still interrupt a test.

Both peers replayed the CE worn armor reload command, but its assertion recognized ammunition only before the vanilla job moved it from queue B into active target B. Both CE reload assertions now recognize either location, and the worn reload check requires a fresh job. Both logs also showed a Snap Out job reconstruction exception during checkpoint load. Snap Out now preserves the toil sequence without querying map regions or rolling a wander destination during multiplayer checkpoint restoration. The next paired run needs to verify placement, worn reload, and Snap Out on the restored colony.

Both peers logged repeated `Mote_MechUncontrolled` rendering exceptions at the pawn body graphic lookup. The multiplayer silhouette guard waits for the linked or cached pawn's renderer and body graphic. The earlier reflection-only dependency warning also appeared on both peers and still has no requesting assembly in the log.

The Release build passed 266 Multiplayer tests and 84 lab tests. The hash-verified build is installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs. The next paired run should compare fixture skip reasons across phases and check the reload and rendering fixes in play.

## Quicktest fixture interruptions and hauling deadlines

Run `26718-14728-7634` completed both phases and produced no new desync archive. Both peers reported 134 passes, two failures, and 23 skips initially, followed by 138 passes, zero failures, and 21 skips after reconnect. The host Bio probe passed with the same pawn, open tab, seven visible tabs, and HSK button atlas across the checkpoint. The report verified 164 of 643 registered player commands on both peers in both phases, leaving 479 without a paired pass. The preceding run verified 181 commands under a different fixture layout.

Snap Out passed in both phases of `2057-25678-15763` and `8426-20668-8916`. Its first phase also timed out in `2124-4984-28622`. In the latest run the order replayed, the counselor was downed, the subject had left the mental state, and the interaction timestamp never advanced. The test now distinguishes those interruptions from a timeout with both participants still available. The same initial phase recorded incapacitated turret and salvage workers. The cause of those injuries is still open. Flame explosions recorded in the later rejoin phase occurred after the initial failures.

Pick Up And Haul delivered the payload in both phases of the previous three runs. In the latest initial phase both peers picked it up after 30 map ticks and reached the old unload deadline at map tick 602. Both delivered it after reconnect. The report did not capture the hauler's job or inventory at the deadline, so the cause of the delay is still open. The test now budgets time from pickup and lets active hauling finish within the existing live-phase deadline. Genuine failures still report the current job, toil, cargo location, and destination. Incapacitation is an explicit skip.

The loadout update and worn armor reload cases were skipped in both phases because their shared inventory fixture was unavailable. That fixture now reserves the occupied cells and connecting path instead of an entire empty 5×5 square. The earlier CE fixes still need a paired run that exercises both cases. Quicktest also records the world seed, map tile, and starting map RNG, plus the damage source when a tracked fixture pawn is downed. The world and fixture conditions can vary between runs even when the peers produce matching outcomes within each run.

The Release build passed 259 Multiplayer tests and 83 lab tests. The regressions distinguish a stopped scenario from a healthy timeout, verify the hauling stages and deadline, and retain the new diagnostics in the full report. The hash-verified build was installed in Quicktest. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items. The next paired run should capture the jobs around any stalled unload and exercise both CE inventory cases with the smaller fixture footprint.

## Worn armor reload replay and the host Bio probe

Run `2057-25678-15763` completed both phases and wrote the combined report. Both peers recorded 145 passes, three failures, and 11 skips initially, followed by 148 passes, two failures, and nine skips after rejoin. No new desync archive appeared. The report verified 181 of 643 registered player commands on both peers in both phases, leaving 462 without a paired pass.

The worn armor control reached the same exception on both peers at ticks 1702 and 9332. CE tried to drop inventory ammunition directly on the wearer's cell and passed the null drop result to vanilla's reload job constructor. The worn control now uses the same checked drop path as the inventory order and can use reachable ground ammunition. The shared reload job constructor rejects missing, mismatched, unspawned, duplicate, and insufficient targets before allocating a job. The loadout update test previously observed the preceding pickup job on the same fixture pawn. It now uses a dedicated pawn with an empty inventory beside the requested stack. The initial wreck test timed out before deconstruction completed. Its fixture now uses a trained salvager with manipulation capacity, and the timeout distinguishes an incapacitated worker from unfinished ordered work. The exact cause of the earlier timeout is still open.

The host log confirmed initialization of the local HSK theme. The Bio probe skipped because it depended on the preexisting UI selection and window state. The planned Quicktest checkpoint now selects an eligible colonist on the test map and opens Bio explicitly. A setup failure gets its own result. The theme snapshot now includes the atlas returned by RimThemes plus the vanilla widget field. Visual confirmation of the host buttons and restored tabs remains pending the next in-game run.

The Release build passed 256 Multiplayer tests and 83 lab tests. The new regressions cover missing and invalid ammunition, minimum reload counts, duplicate targets, and stable selection of a colonist for the Bio probe. The hash-verified build was installed in Quicktest. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## Host theme and inspector after an in-place reload

Run `8426-20668-8916` completed both phases and wrote the combined report and close signal. No new desync appeared. Both peers recorded 138 passes, one failure, and 20 skips initially, followed by 131 passes, zero failures, and 28 skips after rejoin. Wreck cargo and the Snap Out attempt passed in both phases. The report verified 156 of 643 registered player commands on both peers in both phases, leaving 487 without a paired pass.

Quicktest starts the host directly in play, while RimThemesLite normally applies its theme from the main menu on its first draw. The Multiplayer compatibility patch now applies the local theme on the first eligible play frame when that initialization is still pending. On host reloads it checks the selected theme, button atlas, and option color and schedules a reapply if the state changed. Both paths use isolated random state.

A checkpoint rebuilds the UI root and its main tab windows. The restore path now reopens the previous main tab where applicable and runs the selected pawn tab's open callback on the rebuilt interface. The old UI log had an empty selection at both checkpoints, so it could not establish why most tabs disappeared during manual play. The planned Quicktest checkpoint now opens Bio for a test colonist when the host inspector is free. The report checks the same selection, visible tabs, open tab, and local theme assets on the first play frame after reload.

The single gameplay failure was the initial turret reload. The command replayed on both peers and the nearby ammo remained available, but the operator was downed. That interrupted fixture now produces a named skip. The logs do not establish what downed the operator.

The Release build passed 254 Multiplayer tests and 83 lab tests. The regressions cover theme initialization after menu bypass, reopening a fresh visible inspector tab, and carrying the interface result into the report. The hash-verified build was installed in Quicktest. Preflight found zero errors and 41 review items across 148 active packages and 209 DLLs. The next in-game pass should verify the host's rendered buttons and the Bio tab across the planned reload.

## Full Quicktest finishes and exposes three live fixture failures

Run `2124-4984-28622` passed the offline checks and finalized its report. The initial phase ended with 119 passes, three failures, and 37 skips per peer. The rejoin phase ended with 117 passes, one failure, and 41 skips. Both peers recorded the same failures, and the launcher wrote the completion and shutdown signals. No new desync archive was created.

The report parser rejected evidence with spaces, including map coordinates and edited labels. It now preserves and compares the complete evidence string. Regenerating the report from both logs recovered 13 previously pending phase results and verified 141 of 643 player commands on both peers in both phases. The remaining 502 commands lack a paired pass across the full registry. This correction measures existing coverage and adds no new command scenarios.

Both turret reload commands replayed, but both magazines reached zero. CE's reload job searches reachable spawned ammunition, while the fixture stocked only the operator's inventory. The fixture now places permitted ammunition at the gunner's position. Before reloading it confirms a synchronized hold-fire order and verifies the forced target is clear. The full live sequence runs on fresh fixtures even when a previous burst result was retained across recovery.

The landed wreck fixture started with an empty cargo container, and nearby meals could satisfy its old assertion. The fixture now stocks a distinct food item with timed opening deferred and verifies that the exact payload spawns on salvage. Snap Out records the recipient's interaction baseline and compares the changed timestamp against the map's own clock. A timeout includes the counselor's job and distance to the subject. The logs do not show whether a calm attempt occurred in the initial phase.

The Release build passed 249 Multiplayer tests and 82 lab tests. The regressions cover space-containing evidence and peer mismatch detection, the inherited hold-fire binding, the wreck payload, and map-clock timestamps. The build was installed in Quicktest and verified by hash. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs. The next paired run should verify turret reload, wreck salvage, and the live calming attempt in both phases.

## Full Quicktest completes both phases and stalls at result collection

Run `9778-23797-3686` passed the offline checks. The first phase finished with 118 passes, two failures, and 39 skips per peer. Both peers started the rejoin phase at tick 7158 on map 0 and finished with 121 passes, zero failures, and 38 skips. The launcher received no overall summaries before the run was stopped from the console. The run produced no desync archive. Pick Up And Haul passed order and delivery in both phases. The railgun target test passed after reconnect and lacked its building fixture in the initial phase.

Both peers wrote their phase results, but the full-suite report still depended on a one-shot synchronized completion command. The launcher now reads the recorded summaries for the same latest rejoin attempt on both peers. A desync or recovery marker invalidates an earlier summary until both peers finish the replacement attempt. The launcher preserves reconnection failures and writes the result that releases the progress overlay and opens the host's close prompt. The older logs do not establish whether the completion command failed to send or to replay.

The two initial failures were the live turret burst and reload. The turret order replayed successfully in the paused checks, and both live checks passed after reconnect. The live observer now keeps tracking an already dispatched command if the gunner dismounts. A timeout records the turret operator, job, command replay, and ammo state, and skips the dependent reload when the burst failed. The first-phase timeout cause still needs evidence from the next run.

Reprocessing the actual peer logs produced a combined report and retained both initial failures. The report verified 131 of 643 registered player commands on both peers in both phases, leaving 512 without a paired pass across the full registry. The Release build, 243 Multiplayer tests, and 81 lab tests passed. The hash-verified build was deployed to Quicktest. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items. The next in-game pass should confirm the close prompt and capture the initial turret state if it stalls again.

## Full Quicktest stops after the initial 159 scenarios

Run `29389-7163-10264` passed the offline checks. Both peers reported 112 passes, nine failures, and 38 skips in the initial phase. The host created a fresh checkpoint at tick 4329 and the client loaded it with an empty map command history and matching next thing and job IDs. Neither peer logged the start of the rejoin phase before the console ended the run. No desync archive was created during this run. Archive 54 belongs to the earlier run.

The runner now resumes from the server's native player-ready transition and the original map ID. The client publishes the interrupted scenario and completed results with the attempt number before requesting a rejoin. The combined report records the request, the client's loading stages, the server's ready transition, and the next queued attempt. The earlier logs do not identify which local gate blocked the handoff, so the next in-game run must verify phase two starts on both peers.

The live turret test now finds `OrderAttack` inherited by the CIWS and records turret exceptions separately. Previously one missing method marked all seven live scenarios as failures. The paused railgun fixture now keeps its target queued while unpowered, so both peers can observe the target before the clear command. The hauling fixture uses a light, explicitly unforbidden item. A scanner rejection now reports whether it returned a different job and whether the fixture can be reserved and reached. The exact reason for the prior hauling rejection remains open. The existing reflection preload and stale Work Tab reference warnings are still present in the logs, with no established link to the phase transition.

The Release build, 243 Multiplayer tests, and 80 lab tests passed. The regressions cover resolving the registered CE method on a derived turret, rejecting a stale rejoin attempt, and preserving the handoff diagnostics in the combined report. The rebuilt mod was installed in Quicktest and verified by hash. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## Full Quicktest recovery and desync 54

Run `18681-12171-457` reported 134 initial passes, 13 failures and 12 skips on each peer. The launcher was stopped before the rejoin phase finished. The client began replaying older commands after the planned rejoin and threw on missing fixtures and unspawned pawns starting at tick 847. Archive 54 records a map RNG mismatch at tick 7770. At the first retained trace, tick 7741, the peers already had different pawns in the health tick and different next thing IDs (14776 host, 14055 client). The archive does not establish an independent RNG source before the stale replay.

Full Quicktest now requests a current join point for the planned rejoin. On a desync, it waits for the archive, preserves the current failure, and continues the same phase with the scenarios that did not finish on both peers. It restores fixture dependencies and stops when recovery repeatedly makes no progress. The final report compares each matched attempt, retains earlier failures, and supplies the result for the host's close prompt. Both instances show in-game progress.

Confirmed additional fixes cover static synchronized fields registered by attributes, CE generic loadout definition serialization, the CE worn-apparel inventory reload job, and test assertions for inherited turret methods, extended loadout ownership, hold records, Snap Out interaction time, and the ended negotiation job ID. The latest logs also contain a missing Pick Up And Haul order, railgun target rejection, salvage timeout, and a reflection preload warning. Their causes remain open. The next paired run should validate fresh checkpoint recovery and narrow those failures.

The Release build, 242 Multiplayer tests, and 78 lab tests passed. The lab regressions cover retained results, fixture prerequisites, the merged attempt report, and the completion signal. The hash-verified build was installed in Quicktest. Preflight reported zero errors and 41 review items across 148 packages and 209 DLLs.

## Milestone 4: Remaining captured HSK player commands

Added scenarios for 25 more registrations across Locks, Rename Everything, Packable Containers, Tech Advancing, Set Up Camp, Defensive Positions, RimFridge, Armor Racks, and CE autoloaders. Lock checks exercise wanted settings, the lock designation, and owner transfer between doors. The rename checks cover grouped and single-object edits. Rename Everything registered four instance callbacks whose target types had no dedicated serializer. The bridge reconstructs these callback targets from their explicit operands or from the rename dialog's list of selected comps.

The Set Up Camp test checks camp generation and entry for a disposable caravan, then restores the home map. The CE autoloader scenarios require a loaded definition and a compatible neighboring turret. The pinned profile currently contains only a commented autoloader example.

The matching host and client registries contain 198 player-marked registrations from named HSK mods. Of these, 190 have command scenarios, including the conditional cases, and eight are internal Snap Out simulation helpers. Those eight cover a seeded message query, a probability query, a safety branch, reservations, and toil construction. The suite checks the normal calming order, its reservation, and the resulting live attempt through the pawn job. It does not send those internal handlers as player commands or count the job result as eight registered command passes.

The implementation remainder is zero of 190 player commands. The final batch's 23 active player commands still need matching initial and rejoin passes. Two additional commands need an autoloader profile. The next milestone step is to review the paired coverage files and fix fixture or replay failures from the full run.

The Release build and 242 Multiplayer tests passed. Quicktest received the hash-verified build. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items.

## Milestone 4: Hospitality and Combat Extended special orders

Added scenarios for all 23 Hospitality player registrations. The cases check seven guest fields, nine map settings, default propagation across an isolated visiting group, recruitment and dismissal, bed fees and conversion, and vending price and activation. The replay observer matches direct synchronized fields by declaring type and field name. This works for both Hospitality settings and the existing Rimatomics rod field.

Added scenarios for seven CE registrations covering armor repair, worn-armor reload, both apparel weapon orders, and three mech magazine controls. CE now has scenarios for 51 of 53 commands. The remaining two registrations operate an autoloader. The only autoloader building declaration in the pinned mod XML is a commented example. These commands need a profile with an active autoloader and a compatible turret.

The paired inventories contain all 30 new registrations. Across the named HSK mods, 165 of 198 registrations now have scenarios, leaving 33. All 30 new registrations still need matching initial and rejoin results from both peers. The next active-package batch starts with Locks and Snap Out.

The Release build and 242 Multiplayer tests passed. Quicktest received the hash-verified build. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items.

## Milestone 4: HSK mod commands, Combat Extended orders

Eight full-suite scenarios add assertions for 15 native CE player registrations. They cover selected-pawn inventory drop, drop-and-haul and ingest, apparel reload, handing ammunition to another pawn, explicit loadout creation and update, three pickup quantities, forgetting and clearing held-item records, both stabilization order handlers, and clearing a turret's forced target. The runner checks the replayed tab type for reconstructed inventory tabs and the gameplay effect on the selected pawn. Job cases compare the ordered targets and relevant quantities while the map is paused.

Both recorded registries contain the 15 commands. CE now has scenarios for 44 of 53 player registrations, leaving nine: armor repair, two standalone weapon target handlers, three mech magazine commands, worn-armor reload, and two autoloader controls. Across the mods in the pinned HSK profile, scenarios cover 135 of 198 captured player registrations. The remaining 63 include 23 Hospitality registrations. This count uses named mod packages and excludes the base game and Multiplayer-owned registrations. All 15 newly covered commands still need matching initial and rejoin results on both peers. Start the next batch with the nine CE commands and the Hospitality controls.

The Release build and 242 Multiplayer tests passed. Quicktest received the hash-verified build. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items.

## Milestone 4: Combat Extended equipment and loadout creation

Four full-suite scenarios cover six additional native Combat Extended player registrations: bipod deploy and close, both directions of the underbarrel switch, and loadout creation and copy. The underbarrel scenarios exercise independent and shared magazines when the corresponding compiled definitions are available. The loadout scenario checks default slots, a generic slot, distinct copied slots and IDs, and cleanup. Manual bipod controls report a skip if the current fixture or settings hide them.

Scenarios now cover 29 of the 53 player commands registered by `ceteam.combatextended` in both peer inventories. The implementation backlog is 24 of 53. All six newly covered registrations still need matching initial and rejoin results from both peers. The next batch covers CE inventory and pickup actions, followed by mech ammo, armor and medical actions.

The Release build and 242 Multiplayer tests passed. Quicktest received the hash-verified build. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items.

## Full-suite setup failure and desync 53

Both peers in run `2006-32465-10140` failed in `PrepareFull` during the initial phase with the same LINQ uniqueness exception. Neither peer reached the command assertions or rejoin. CE fixtures now select the first assignable equipment component as Verse does, and setup exceptions identify the failing stage. Mono omitted the immediate caller of `Single`, so the original failure still needs a two-peer replay. The implementation backlog for Rimatomics and Dubs Bad Hygiene remains zero of 86. This run adds no verified commands.

The only reported join difference was Map Preview. After removing the two window settings from the actual host file, three indentation nodes survived XML parsing. Comparison now treats such a block as empty. The client can omit that file. SkyAI also threw on both peers while equipping generated pawns. Its multiplayer equipment path now requires a ready pawn and a usable primary weapon and breaks inventory ties by thing ID.

Desync 53 predates this full-suite run. By tick 4881, pawn 1090 had job ID 566 on both peers, but the host was collecting thing 27891 and the client was equipping thing 27890. Map RNG and the next job ID still agreed. The host's movement-related filth draw on tick 4882 came later. CE now orders inventory counts by definition name before its loadout planner consumes generic slots or picks excess items. The archive does not identify the original job giver. Future CE loadout job traces retain the decision tick, primary weapon, target, count and inventory to help distinguish ordering from differing inputs.

The Release build passed 242 Multiplayer tests and 76 lab tests. Quicktest received the hash-verified build. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items. Next verification is a full initial and rejoin run. The generic preload exception and stale Work Tab pawn save reference in the peer logs have no established connection to either failure.

## Final Rimatomics and Dubs Bad Hygiene command batch

Matched the final 24 Rimatomics registrations and seven Dubs Bad Hygiene registrations by signature against both captured registries. Added scenarios for all 31, including the reactor's synchronized field. The pinned profile schedules 28 newly covered commands. Three commands on the legacy hygiene assignment component have conditional scenarios, because neither its component nor its properties class is referenced by the deployed XML. Runtime eligibility uses the loaded definitions.

Implementation remainder for these two packages: 0 of 86. Verification remainder for the final batch: 28 active commands still need matching initial and rejoin passes; three conditional registrations require a profile with their component. Run the full suite and inspect the paired phase results before changing either mod's stability rating.

The final build passed 239 Multiplayer tests and 76 lab tests. Deployment to Quicktest was hash-verified. Preflight reported zero errors and 41 review items across 148 active packages and 209 DLLs.

## Temperature, flow, modes and target orders

The full suite adds scenarios for 45 more distinct player registrations verified against the host and client registries. Rimatomics adds 20 and Dubs Bad Hygiene adds 25. The two batches together implement checks for 25/49 Rimatomics commands and 30/37 hygiene commands. All 45 additions still require two-peer initial and rejoin results. The remaining implementation backlog is 31 commands (24 Rimatomics, 7 hygiene). The hygiene remainder is the two active gender controls, three registrations on the unused assignment component, irrigation zone creation and sewage dumping. Rimatomics still needs research and trade fixtures, fuel and upgrade transactions, and additional launch and weapon controls.

The installed transformer capacity handlers read local Shift state at replay time. The expected change with Shift released is 10,000; holding it changes the increment to 1,000. Asymmetric input is a candidate cause of divergence. The new case checks the expected capacity on both peers. It does not synthesize keyboard input.

The build passed 239 Multiplayer and 76 lab tests. Deployment to the existing Quicktest profile was hash-verified. Preflight checked 148 active packages and 209 DLLs with zero errors and 41 review items.

## Batched command coverage: Rimatomics and Dubs Bad Hygiene

Added ten in-game command regressions (20 replay steps per phase), bringing the queued full-suite scenario count from 29 to 39. The two packages have 86 player registrations in the captured registry. The batch covers 10, leaving 76 outside this batch: 44 Rimatomics and 32 Dubs Bad Hygiene registrations. All ten new scenarios await an initial and rejoin pass in Quicktest. The remaining controls include target selection, assignments, temperature and flow changes, and research transactions, which need their own state assertions.

The full test report now counts distinct registered methods with matching gameplay assertions on both peers in both phases. Coverage files enumerate the entire player registry for each phase, including unverified IDs. The existing registry contains 643 player IDs. A project-wide verified remainder is pending a fresh four-file capture. Offline verification passed 76 lab tests and 239 Multiplayer tests.

## Milestone 3: ArchitectSense building order regressions

The full suite now exercises both build definitions observed in the rejected commands. The client submits a single-cell designation through the actual ArchitectSense menu item. Both peers observe the normalized build command on the target cell and check the resulting blueprint. The host cancels it through the regular cell designator. The human sleeping spot uses an east-facing footprint to exercise rotation.

Remaining in the two recent regression batches: 0 of 4 scenarios left to implement; all 4 await an in-game pass on both peers in both the initial and rejoin phases (2 Extended Loadout and 2 ArchitectSense cases). There are 29 named queued command scenarios in the full runner, excluding its live and smoke checks. The build passed 239 offline Multiplayer tests and was deployed to Quicktest. Preflight found 0 errors and 41 review items. Next milestone 3 implementation gap: exercise the chance-based drug decision from the actual hauling job entry point; the current smoke test directly queries the pawn. Project-wide remaining action coverage still requires matching passing cases to the runtime inventory.

## Milestone 3: Extended Loadout command regressions

The default full in-game suite now runs `ce-personal-loadout-owners` (five replay steps) and `ce-extended-loadout-columns` (four replay steps) in its initial and rejoin phases. The scenarios invoke the registered handlers used by the loadout controls. Both peers check the resulting state of two fixture pawns. These tests exercise command replay and ownership; opening and rendering the assignment dialog is a separate coverage gap.

The Multiplayer build passed all 239 offline Multiplayer tests and was deployed to Quicktest. Preflight found zero errors and 41 review items across 148 active packages and 209 DLLs. The next verification is a fresh two-peer `--test-all` report showing both named cases passing in both phases. The ArchitectSense building order remains a priority for milestone 3.

## Offline audit of command replay and visual inputs

Quicktest's 209 DLLs across 148 active packages produced six designator reconstruction candidates, eleven CE loadout command/owner pairs and eighteen visual-input paths to shared writes. The report identifies ArchitectSense category items, the CE personal loadout getter (with the command and worker logged by both peers), and the path from a shooting verb's draw position through both casing helpers to FilthMaker. These are static signatures that remain visible when a compatibility patch intercepts them at runtime.

All 75 offline lab tests passed, including three new regressions covering each rule and safe counterexamples. Next, review the reported designators in ExpandedRoofing, HaulToBuilding and PlanningExtended against their actual wire representation and serializers before promoting them to confirmed defects.

## ArchitectSense orders and personal loadout edits

Run `3132-16970-22505` produced no new desync archive. Both peers logged 25 rejected ArchitectSense building commands and four failed CE loadout slot edits. The inventory recorded SleepingSpot and AnimalSleepingSpot orders and the Extended Loadout management dialog. Both smoke summaries reported six passes and eight skips. The full-suite report is from an older session.

Confirmed command failure: ArchitectSense wraps the normal build action in a category item with no parameterless constructor. Multiplayer tried to instantiate that UI class on receipt. All designation modes now send its underlying build definition, rotation, material and source precept through the standard build serializer.

Confirmed serializer defect and probable cause of the CE errors: a pawn's personal loadout is stored in Extended Loadout's assignment dictionary, outside CE's global registry. Reading only its integer ID can return null or an unrelated global loadout. The worker now identifies global loadouts by object identity and encodes personal and composite loadouts by pawn and role. The same owner encoding applies to slot references. Column assignment is synchronized and slot membership is refreshed after synchronized edits. The failing packets did not record their loadout IDs.

A death-thought calculation also aborted while enumerating a mutable pawn roster. The relation pass now takes a snapshot of that roster before calling opinion and relationship code. The original nested mutation was not identified. Both the reflection-only lookup warning and the isolated sound theme error lack an attributable stack; six destroyed-pawn save warnings also remain open.

The production build passed 239 Multiplayer and 72 lab tests. Deployed Quicktest SHA-256 is `8731ADB55B29DA88B7F820EB8B37D23F936DAE3B4F1B5169699A8F859C6F6A45`. Preflight checked 148 packages and 209 DLLs with zero errors and 41 review items. Verify a category build order and add both a specific and a generic item to a pawn's personal loadout from the client, then inspect the result on the host.

## Group drafting and shell casings, archives 50–52

Quicktest run `9274-15013-1304` produced three archives. In 50 both peers reached trace 2396 with the same stack, RNG and next thing ID (23116). By trace 2397 on sync tick 3982 only the client's counter had advanced to 23117. The interval spans Degradation's burst roll and the completion of a CE shot. CE can create permanent casing filth using a rendered draw position, with allocations inside a pushed RNG state excluded from ordinary stack tracing. Multiplayer now uses the firing thing's map cell for this filth and allows it only inside the completed shot. Animation-only casing drops remain visual. Debug archives now record positive thing-ID allocations inside an isolated RNG scope with their call path. The archive does not prove which method allocated 23116.

Archives 51 and 52 reproduce the same divergence during group drafting at sync ticks 6687 and 7840. Pawn 22191 entered the wait driver's automatic ranged attack check. The client rolled for a melee verb; the host proceeded to the next pawn's job allocation. The ranged check discards any melee result. It now skips that fallback on the queried pawn while preserving the normal ranged getter and actual melee attacks. The reason for the original difference in cache availability remains unknown.

Join logs identified just one config mismatch: the host had saved its Map Preview window size and toolbar position, while the client had no settings file. Both the join comparison and its details now omit layout-only Map Preview files and compare any remaining settings. The two manual smoke logs each reported seven passes and seven skips. The latest full-suite launcher report predates this run. Both peers also logged a reflection-only dependency lookup error without an assembly name or attributable stack.

Production build passed with 236 Multiplayer and 72 lab tests. Quicktest DLL SHA-256 is `F9B3C0FC0D35DF984257BA19A2024984787FD0AFB1CA532AC8B5F5212B26C17F`. Preflight checked 148 packages and 209 DLLs with zero errors and 41 review items. Repeat the group draft and a CE burst with different camera positions to check runtime behavior.

## Combat and rejoin, archives 48 and 49

Quicktest run `12963-14067-11428` was an ordinary two-peer run. In archive 48 the first visible mismatch in the available context is trace 1618 at sync tick 16154. The blood smear had ID 30863 on the host and 30864 on the client with identical RNG state and stack hash. At trace 1626 the client processed Fire30862 while the host advanced to gas diffusion. An ID-dependent tick schedule can amplify this difference. The originating allocation is unknown. In archive 49 at tick 16925 the host ended Human28157's job and allocated another job ID while the client advanced to the health tick. Its failing toil condition is unknown. Detailed trace hashes now include the shared thing-ID counter and persistent thing ID. Job-end and stance events have a separate bounded history so a busy battle cannot displace them with ordinary tick samples.

Both peers failed to parse SkyAI's saved AssaultColony graph nodes. The installed SkyAI binary writes LordToil objects using LookMode.Value. The override saves the owning lord ID and graph index, resolves references after graph reconstruction, and recovers an old display name when it uniquely identifies a node in the pawn's graph. Missing squad references are removed after cross-reference resolution. SkyAI warmup reactions now require a target pawn's mind and job trackers. The determinism audit flags the invalid dictionary value mode. Of seven mod DLLs containing both LordToil and Scribe_Collections metadata, only SkyAI matched.

Host logs recorded 164 disabled-region warnings. Fire respawn recomputed its spread timer through CE's room-dependent interval and random initialization. Multiplayer checkpoints now retain the spread and smoke timers and skip the spread roll on respawn. Old checkpoints default both counters to zero. Both peers also registered the same damagedThings reference list twice for ExplosionCE32453. The CE override now defers four inherited fields to the base explosion serializer and saves CE height and merge flags.

During both rejoin checkpoints pawn 28251 retained its story tracker, faction, tab definitions including Character, and normal option color. No inspector tab was open at either boundary. Actual rendered colors and restoration of an open Bio tab still need an in-game check. A relationship reference to missing pawn Human23267 was also logged. Its lifetime before the checkpoint remains unknown.

Production build and 233 Multiplayer plus 72 lab regressions passed. Quicktest DLL SHA-256 is `36661FB090AC2B72E0C8E646F84A3125BA9C8662F0F0A925D497F71683895691`. Preflight checked 148 packages and 209 DLLs with zero errors and 41 review items. The next runtime check is a two-peer battle and rejoin with active fire, explosions, and a selected colonist's Bio tab open.

## Host inspector reload and desync 47

Quicktest run `13708-14222-8690` completed the join. Archive 47 first shows different combat stances for Alien_Dova19815 at sync tick 15192. The client still had two warmup ticks left while the host had a mobile stance. At tick 15194 only the client entered CE's shot warmup completion and Degradation's jam check. The host queued a fresh rejoin checkpoint at tick 15521, after the divergence. The latest full-suite report belongs to an older run.

The host formerly replaced the selector's internal list after rebuilding the play UI. The reload now resolves objects on the current map, selects them through the game API under an isolated RNG state, and restores the previous inspector tab when available. RimThemes Lite formerly added a loader component every time the same camera received a scene notification. The checkpoint now reuses its existing loader. Debug logs record the selected pawns, story tracker, factions, tab definitions, open tab and normal option color on both sides of a reload (`HSK_UI_RELOAD`). The original logs do not establish which change affected the displayed colors or why only Health remained. To verify, select a colonist with Bio open and reconnect the client while that pawn remains selected.

Stance assignments now record the old and requested stance, duration, target and verb in the debug archive. The report includes earlier stance assignments still retained in the same opinion for the affected pawn. The event that initially changed the stance remains open. Both logs also contain SkyAI warmup exceptions. Separately, the host logged room queries during fire respawn and a Mono patch-generation error from the later debug action LogAllPatch. These need separate verification. The Multiplayer game-component getter now supports diagnostics while a world is starting before the network game exists.

The production build passed 227 Multiplayer tests and 71 lab tests. Quicktest has DLL SHA-256 `ACD92D49EA1A16E0ADAF9EE627B3D316F39356BDE527745B95A87BE93089DFD9`. Preflight checked 148 packages and 209 DLLs with zero errors and 40 review items.

## Client disconnected before world download

Quicktest run `16044-20586-28379` rejected two localhost connections with `SyncRegistry`. Both peers reported identical command and serializer hashes and `ready=False`. Both logged the same initialization failure in the CE shield-owner patch. Its compiled call required the four-parameter Harmony `AccessTools.MethodDelegate` overload. All four active provider DLLs lack this overload. The failure happened before world download or gameplay. Archive 46 and the last full-suite report belong to earlier sessions.

The shield owner, pause-lock registration and optional Mod Manager callback now bind delegates through the runtime reflection API. The join readiness log reports patch-loading errors and required CE registrations separately. Preflight compares compiled Multiplayer calls to `AccessTools` with the exact method signatures in each active Harmony DLL. The previous build produced four preflight errors for the missing overload. A regression checks two same-name generic overloads against a binary with a changed parameter type.

The production build passed along with 219 Multiplayer and 71 lab tests. The deployed Quicktest DLL has SHA-256 `70DD073F8A96282B04796B68B49A9118BA39549129EE52FAF5269D18ADA03F32`. Preflight checked 148 packages and 209 DLLs with zero errors and 40 review items. A fresh two-peer join is the remaining runtime check.

Separately, the host exhausted 120 attempts generating a ranged tribal leader. The recorded final rejection was a disabled Shooting skill. Faction generation failed and the saved world contained unresolved references to `Faction_18`. The previous session did generate the same pawn kind successfully. The failing pawn's disabling traits, backstory and genes are unknown. This world-generation issue remains open.

## Combat Extended full-suite expansion

Quicktest includes eleven additional command scenarios and two live checks in each full-suite phase. They cover handheld fire and aim modes, KPV ammo selection, M16 unload and reload, knife inventory transfers, melee targeting and attack orders, CIWS filters, turret arc settings, attachment edits and loadout management. A rifle reload must refill the magazine after an observed order. The melee test compares the practice target's hit points while the equipped knife carrier is adjacent and attacking it. The attachment case discovers platforms and links from loaded definitions. The prepared mod XML contains no attachmentLinks entries, so the runtime result may be a named skip. Installation at the modification bench remains a separate coverage gap.

The production build passed and all 219 offline Multiplayer tests passed. The deployed Multiplayer SHA-256 is 01915B4C5059303D3E92D4C3D2CCBFC04B857E17076D0454ADEB21DF97F145E6. Preflight checked 148 active packages and 209 mod DLLs with zero errors and 40 review items. A full two-peer run is pending. The command plan lists remaining equipment-specific fixtures.

## Full Quicktest command coverage

The full launcher now exercises two Defensive Positions cases and a Core SK Stargate transfer alongside all previous cases. Two fixture pawns save, recall, and clear distinct position slots on their respective handlers. The squad case assigns two members, replaces them with one, and clears the slot. The gate case leaves one identified pawn in faction-owned transit for the join point. After reload it resolves the original gates by ID, checks cargo and charge, and uses the receiving gate's recall gizmo. Both gates are on the same map. Squad commands use the gameplay callbacks behind the hotkey. Physical keyboard input and squad persistence through a checkpoint remain separate coverage gaps.

The production build passed, all 219 offline Multiplayer tests passed, and Quicktest preflight reported 148 active packages, 209 DLLs, zero errors and 40 review items. Deployed Multiplayer SHA-256 is F4B9913E96C6EB65540462366016AB8A161B387A8803C125B02E0ADF288C55EB. The next two-peer run should report defensive-position-formation, defensive-squad-members and stargate-checkpoint-transfer in both phases. The subsequent CE expansion is documented above.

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

Reports are stored in `.lab/r/HSK-quicktest/Client/MpDesyncs/`. Archive identifiers may be reused by future runs.

### World download traffic during join and rejoin

The latest host and client logs still belong to Quicktest run `6252-31492-6896`, which produced Desync-45 and Desync-46 before the fixes below were deployed. The last full-suite report still belongs to run `10886-31732-14869`. The follow-up counted 31 missing-handler messages in `ClientLoading`, including 20 time-control updates, seven cursor updates, and four keepalives. They occurred both on the initial join and on rejoin after the two desyncs.

The server sends all three updates unreliably. They can arrive while the reliable world snapshot is still being downloaded. The waiting phase already discarded these packets. Once the download started, the same packets reached the missing-handler path. Both phases now discard the three transient updates. The regression cases also cover the world data handshake and reliable gameplay packets, which can be treated as stale only before the snapshot starts. `HSK_LOAD_NETWORK` records counts by phase once per completed snapshot download.

The logs also contain a reflection-only assembly resolution warning with no requesting assembly or stack. The active DLL review found Dubs Performance Analyzer using reflection-only loading when locating a DLL for its debugger action. Prepatcher has a resolver callback that logs a request and returns no assembly. The available logs establish neither as the origin of this warning. The next two-peer run needs to confirm the loading traffic change and the previously deployed gameplay fixes.

The release is deployed to Quicktest. All 219 Multiplayer tests passed, including nine new download-phase regressions. Preflight found zero errors across 148 packages and 209 DLLs, with 40 review items.

### Desync-45 and Desync-46 during a battle and colony session

Quicktest logged the initial host snapshot at tick 0. The client detected Desync-45 at tick 7025 after a first differing trace at 7009, then the same connection received a new world snapshot after the host reloaded at tick 7466. The client detected Desync-46 at tick 11880 after a first differing trace at 11874, then received another world snapshot after the host reloaded at tick 12229. Both reloads followed a desync on the existing connection. Quicktest enables fresh join points on join or recovery and leaves the autosave and immediate desync triggers disabled. The second reload happened near a disk autosave in the log. The server now records the join point trigger, tick, and revision with `HSK_JOIN_POINT` at queue and completion, so the two events can be distinguished in future runs.

| Archive | Earliest evidenced divergence | Fix and remaining evidence |
| --- | --- | --- |
| Desync-45 | At tick 7009 trace 1768, while replaying **Make colony (While You're Up)**, the host removed filth while the client reached a thing with components. The RNG still matched. The following traces contain the same destruction paths in a different order. | The shared vanilla `GenDebug.ClearArea` sorts each cell's removal snapshot by thing ID before destruction. This covers the base debug action and mod callers, including While You're Up. The old trace records call stacks but omits the ordered thing IDs and cannot establish whether the cell inventories differed before the clear. |
| Desync-46 | At tick 11874 trace 5223, the host alone reaches the inspiration roll for `Human10791`. Both peers then make five snow mesh refresh rolls from `LivingFrost9981`, shifted by the host's extra draw. | Keep RNG for snow mesh refresh outside the simulation stream for all snow sources and preserve snow depth and path costs. A separate confirmed same-tick mood cache can be warmed by local reads. Preserve the simulation cache across interface reads. New traces record the actual inspiration gates and mood used by the game. This archive lacks the inspired status, wake capacity and mood on both peers, so it cannot identify which gate diverged. |

Both logs also show SkyAI reading a warmup verb on an ended stance, CE passing damage through a dropped shield's wearer-dependent code, and three crafting toils reaching the missing dominant-ingredient dereference after reload. The fixes make SkyAI's verb read null-safe, keep unworn shields on the vanilla damage path and isolate shield feedback RNG, and end an invalid unfinished-item bill before it splits or despawns materials. There is also a stale letter target for the removed Anomaly monolith and a one-off out-of-bounds lookup during debug explosions. These warnings have no matching first divergent trace in the supplied archives.

The two peers reported identical runtime command and serializer fingerprints in this session. The updated release is deployed to Quicktest. All 210 Multiplayer tests passed, including 11 new regressions. Preflight found zero errors across 148 active packages and 209 mod DLLs, with 40 review items. Two-peer verification should compare the new join point cause with the replay boundaries and compare the inspiration gate traces if the mismatch recurs.

### December 5 full Quicktest and Desync-42 through Desync-44

Full run `10886-31732-14869` launched both peers. The launcher held its compiler output open while the lab test project tried to rebuild the same DLL. The launcher now runs from a private copy, so nested builds and other lab commands can update their outputs. At sync tick 719 both peers failed fixture preparation in `AdjacentClear` after the earlier placements consumed the worker access cells. Full Quicktest now reserves building footprints, interaction or adjacent worker cells, and the hauling lane before it spawns anything. A failed spawn rolls back its temporary objects and stockpile.

The partial fixture left a Core SK wreck with null cargo, which threw on both peers in `ShipWreckLanded.Tick`. Both landed pod classes now initialize missing cargo on spawn or load and skip deployment when the map or container is absent. A separate CE weapon fallback attempted to suspend a job that had already ended. The shared suspend entry point now skips empty jobs while preserving active-job cleanup.

| Archive | Earliest evidenced divergence | Shared-path fix |
| --- | --- | --- |
| Desync-42 | At sync tick 6142 the host alone drew map RNG while selecting a shooting target through SkyMind after a draft command. The client advanced to the next world draw. The comparison contains no target candidate list or effective-verb snapshot. | Weighted shooting selection uses stable candidate IDs for vanilla and mod callers, including SkyMind. |
| Desync-43 | At sync tick 5552 both peers entered the colony wander-root draw for `Human619` with matching RNG. The first differing trace has the same draw with different stack depth. At trace 44 the downstream path search chooses a different branch with the RNG still matched. | Order valid wander cells by coordinate and buildings and fallback pawns by ID before the existing random choices. |
| Desync-44 | At sync tick 13869 the peers matched through trace 5753. The host then damaged `Filth_Fuel28649`, while the client had moved on to `ExplosionCE28925`. The RNG still matched at trace 5754. | Standard and CE explosions use an ID-ordered snapshot of things in the affected cell. |

New archives include raw and normalized candidate fingerprints and the first normalized candidates around shooting, wander-root selection, and blast processing. These changes cover confirmed order-sensitive inputs. The recorded archives lack the earlier candidate membership and effective-verb state needed to establish that order caused every divergence.

On reload the debug palette opened while the world existed and its UI was still unavailable. Dialog initialization now notifies the world selector when it is ready. The While Your Up colony debug action sent occupied terrain cells to its zone designator and assumed the stockpile existed afterward. The action now validates cells, sets priority only on an existing stockpile, and restores the god mode and destruction flags on every exit. The original exception skipped that restoration.

The updated build is deployed to Quicktest. All 70 lab tests and 187 Multiplayer tests passed, including the launcher file-lock regression and the fixture placement, cargo, job suspension, dialog, and colony-debug regressions. Preflight reported zero errors and 40 review items. The next full two-peer run will verify fixture setup and rejoin and collect candidate fingerprints if a combat or movement desync recurs.

### Desync-41 and repeated resync requests

The client smoke run reported four passes and eight skips. The first and third battle commands produced identical pawn rosters, RNG, and state hashes on both peers. The intermediate battle failed on both peers because the ordinary pawn request selected Anomaly's `CreepDrifter`. The battle roster now excludes creepjoiner forms, which require a separate generation request.

At sync tick 10109 and map tick 4078, both peers matched through trace 967 with RNG state 1188159668259670. The host then finished the current toil sequence for `Ratkin25661` and allocated the follow-up job through `EndCurrentJob`. The client continued to the health tick of `Ratkin25691`. After accounting for the extra ID trace, the immediately following health draws matched. At map tick 4079 the host began a new job search for `Ratkin25661` and consumed RNG in the priority sorter. The archive has no job or toil state for `Ratkin25661` on the client at the first difference. The new job trace captures both peers' current job, toil progress, stance, path state, and ID counters around the differing tick.

The related active-mod review found two confirmed process-wide gameplay inputs. Hospitality left the latest `DriverTick` worker in a static field used to veto forbidding. The fix makes the worker local to the executing driver or toil transition and restores the nested political guard on exceptions. SkyAI used one warmup latch for all pawns, and reload could start with a different latch. Multiplayer now uses SkyAI's existing persisted per-target `lastHarmTick` cooldown. These are verified hazards in the same job and stance paths. The archive does not establish whether either caused the first toil difference. The audit now points to these static fields and their writers. Common Sense also allocates a cleaning job before checking whether there is anything to clean, which is a separate candidate in the same job-ID class.

Two resync clicks sent two `Client_RequestRejoin` packets. The server disconnected the client on the second packet in `ServerLoading` even though the host completed a fresh checkpoint. The client now enters loading before sending the request, the server keeps the same snapshot task on duplicates, and the playing connection ignores duplicates while the client is still catching up. Only the obsolete gameplay packets already in flight before the snapshot are ignored in client loading. The client log also showed an empty minified EMP container throwing on every draw. Both minified drawing paths now skip empty contents while the shared tick retains responsibility for cleanup.

The build is deployed to Quicktest. All 156 focused Multiplayer tests and 61 lab tests passed, and profile preflight reported zero errors. The static audit reported six shared job-context candidates, including the verified Hospitality and SkyAI paths. The next in-game check is a live battle followed by a resync. If a pawn finishes its job at a different tick, compare the `Job transitions around the difference` sections for that pawn in both traces.

### Combat reload and catch-up after full colony setup

The run used the Core_SK pawn-generation audit build. It connected without a mismatch dialog. Both peers ran **Make colony (full)** and produced identical `HSK_BATTLE` records at ticks 2148 and 2244, including pawn IDs, xenotypes, state hashes, and RNG counters.

| Report | First evidenced divergence | Scope and verification |
| --- | --- | --- |
| Desync-39 | At sync tick 2935 and map tick 602, the peers matched through trace 617 while `Human32384` fired. The client alone allocated a job ID in Combat Extended's `CompAmmoUser.DoOutOfAmmoAction`. The pinned method's direct `MakeJob(JobDef, LocalTargetInfo)` call equips a viable weapon from inventory. The following RNG draw matched once the extra ID trace was accounted for. | Capture both peers' current gun, ammo, magazine, active job, god mode, live inventory IDs, cached weapon and ammo order, and selected action before reload and out-of-ammo decisions. Check live and cached inventory reads in CE's melee/ranged fallback, reload and pickup paths, including the Simple Sidearms and Degradation interactions. If equivalent live inventories yield different cached decisions, share a deterministic live selection path before allocating a job. If the inventories differ, trace the earlier mutation. |
| Desync-40 | During reconnect, the client replayed **Make colony (full)** and both battles. The earliest visible difference is the first battle replay at tick 2148. It selected hostile faction 6 instead of 8 and had already spent 13,392 more map RNG draws before generating the first pawn. At tick 3691 the two traces already had different world and map RNG, and the same `Human380` health check only exposed the existing difference. | Fingerprint the checkpoint before save and after load, then bracket the full colony command and the first battle with world/map RNG, ID counters, pawn roster, and inventory fingerprints. Compare a replay from before **Make colony (full)** with a checkpoint after it. The archive starts tracing after the earlier divergence, so it cannot distinguish changed checkpoint state from the first divergent command or tick. |

The same run logged separate exceptions on both peers. SeedsPlease calls `Contains` on a nullable planter `sowTag` in its sow job, and the exception occurs both in the normal work scan and when While You Are Nearby calls `HasJobOnCell`. Check both planter branches, missing seed targets, and whether work eligibility queries allocate jobs or draw RNG before selecting actual work. Core_SK's Xenon Ion Turbine also reached the heat routine without a map. Neither exception is the first differing trace in these archives. Extend the audit from local cache reads and discarded IDs to inventory queries leading to gameplay job allocation, and add a replay regression that compares a whole command sequence across a save/load boundary.

The recovery build uses live CE inventory entries ordered by thing ID for shared ammo and weapon decisions. Both reload paths ignore local god mode during simulation, and interface-only inventory refreshes no longer set CE's saved pickup flag. A bounded reload trace records each peer's gun, ammo, magazine, inventory, cache, job, and RNG. The audit now follows cache and god-mode reads from job creation and flags RNG reached by work eligibility probes.

When automatic join points are enabled, an explicit rejoin after desync waits for a checkpoint newer than the one available when the error was reported. The server reuses a suitable checkpoint or creates one for waiting clients. This keeps the known divergent command history out of recovery and introduces a host save/reload when a fresh checkpoint is needed. `HSK_REPLAY` records world and map RNG, next IDs, and pawn inventory fingerprints around save/load and the colony and battle commands. The original #40 replay divergence still has to be located using those boundaries.

SeedsPlease now tolerates absent planter tags and compares carried seeds with the sow job's plant definition. Both Core_SK heat-generating buildings finish their component tick and skip map work if the component tick leaves them without a map. Work eligibility probes that allocate jobs or draw RNG remain an audit candidate until a replay identifies the first differing probe.

The build is deployed to Quicktest. All 137 focused Multiplayer tests and 51 lab tests passed. Profile preflight reported zero errors. The new audit categories reported 26 job-decision inputs and 58 work-eligibility RNG paths, including Combat Extended's failed fallback and SeedsPlease's randomized adjacency scan. The next two-peer run should cover weapon fallback with spare gear, a fresh checkpoint on resync, and a sowing job with seeds already carried.

### Join warning and test battle replay

The join warning showed matching RimWorld and Multiplayer versions, mod order, loaded files, and defs. The only differing checked setting was HugsLib's `quickstartSettings`. Quickstart was disabled on both peers, and only the host stored `ScenarioToGen=Crashlanded`. The comparison now ignores HugsLib's own quickstart and log-publishing preferences. It still compares the gameplay sections in the same XML file, including Allow Tool and Defensive Positions. The join dialog and its log use the same comparison and report the keys of changed config files.

The in-game smoke suite reported four passes and eight skips before **Make colony (While You're Up)** and **Spawn test battle (5 vs 5)**. The host log hit Unity's message cap after receiving repeated `Client_Cursor` packets in `ServerJoining`. Cursor and selection updates now wait for the playing connection state and the end of catch-up.

| Report | First evidenced divergence | Action |
| --- | --- | --- |
| Desync-36 | At sync tick 12654 and map tick 8469, the first two battle RNG traces matched. The host then consumed an extra RNG draw in Core_SK's weighted xenotype selection. The client allocated the first pawn ID without that draw. | The battle fixture now selects the xenotype explicitly using the chosen faction and stable candidate order, with one shared roll per pawn when Biotech is installed. The battle log includes each request's kind, requested and resulting xenotype, pawn ID, and RNG before and after generation. The state hash includes health and the primary weapon ID. |
| Desync-37 | On the first reconnect, the client replayed the battle. At sync tick 14311 and map tick 10062, the first paired trace already had different RNG and pawn IDs. The client ticked the health of `Human23682`, while the host ticked inspiration for `Human746`. | Compare the battle generation rows and state hash on both peers, then verify reconnect replay from a checkpoint before the order. |
| Desync-38 | On the second reconnect, the client replayed the battle again. The map RNG failed at sync tick 14581 and map tick 10332. The archive contains only the client's trace for that interval. | Treat it as a repeat catch-up failure until a paired trace identifies a separate cause. |

Core_SK's starter-pawn prefix writes directly to shared pawn-kind defs. It can change the default faction, gear and tech-hediff options. The same prefix's general generation branch derives xenotype weights from the kind's default faction, and the engine skips the RNG draw for a one-entry list. Humanoid Alien Races may substitute the kind for colonist, refugee, or slave requests. Skynet changes the ideology request flag. The archive does not capture the selected kind or xenotype table on both peers, so the exact reason the client's Core_SK branch consumed no RNG remains open. The related full-colony failure in Desync-26 warrants checking the same mutable inputs before applying a general pawn-generation fix.

For a future paired runtime trace, record the incoming and effective kind, faction, xenotype candidate count, tech-hediff options, and RNG around the first generated pawn. That would distinguish a changed request from a changed shared def before either appears as a map RNG mismatch.

The build is deployed to Quicktest. All 110 focused regression tests passed. The two recorded HugsLib files compare equal with the new policy, and profile preflight reported zero errors. For the in-game verification, start a fresh Quicktest, repeat the colony setup and battle, and reconnect after the order. Compare the two `HSK_BATTLE` rows for the same tick on both peers.

### Core_SK pawn generation audit

The profile audit now reports pawn definition writes, RNG consumers of the written fields, starter/raid/recruit generation entry points, viewed-map dependencies, and viewport-dependent effects on those paths. It includes engine consumers and predicates passed to selection routines. The evidence comes from bounded call paths and marks candidates for review. It does not prove that a nearby definition lookup supplied the receiver of a field write or that the RNG call executes on the same branch.

| Path | Confirmed behavior in the pinned assemblies | Fix |
| --- | --- | --- |
| Starting pawns | The Core_SK xenotype prefix writes the default faction and ten apparel, weapon, and tech-hediff fields on shared pawn-kind defs. Startup happens before hosting, so a joining process can have the same definitions on disk with different live field values. In Desync-26 at tick 10093, both peers reached the parent pawn's tech-hediff generator with the same RNG. The first differing call was the host's budget range draw versus the client's direct chance draw. | Preserve the scenario overrides during the starting-pawn request and restore the definition fields on return or exception. This also covers the initial generation before Multiplayer starts. |
| Regular and portal raids | Core_SK uses the locally viewed map's hostile count to remove additional pawns once the generated group exceeds its raid cap. Vanilla and PortalRaid both pass the incident target tile through the group parameters. PortalRaid also runs visibility-dependent heat glow, fire glow, and meta-puff effects between generating its pawns and creating the portal. | Use the destination map for the hostile count, retaining the ordinary cap when the tile has no loaded map. Use the presentation RNG scope for the three visual effects. |
| Recruits | Core_SK WandererJoin filters pawn-kind candidates by their shared default faction. The traitor variant picks a disguise from the locally viewed map even after spawning the recruit on the incident target map. | Keep the original pawn-kind faction available through starter cleanup. In multiplayer and during reload, use the recruit's spawned map for the disguise candidate pool. |

The static evidence confirms these failure mechanisms. The recorded archives do not identify the exact changed pawn-kind fields on both peers, and contain no separate trace of the raid cap or recruit disguise firing. The next manual checks use a Biotech starter scenario, a raid above the cap with different maps viewed on each peer, and a traitor recruit on a colony map that one peer is not viewing. The wider audit also surfaced Combat Extended's `HostilityRaider.TryRaid` as a viewed-map candidate for a separate review.

The build is deployed to Quicktest. All 122 focused Multiplayer tests and 49 lab tests passed. The deployed audit scanned 209 DLLs from 148 packages, reported 40 pawn-generation evidence rows for Core_SK, and verified that the restore code covers all 11 fields written by the pinned starter prefix. Profile preflight reported zero errors. Gameplay verification uses a fresh two-peer session.

### Gameplay RNG and reconnect audit

The full RNG scan covered 148 active packages and 209 mod DLLs and produced 544,586 candidate paths. Reviewing direct gameplay calls into Unity and .NET RNG exposed three paths that can diverge with the same command history. The installed assemblies establish these risks independently of the existing desync reports.

| Package | Earliest divergence | Fix and regression coverage |
| --- | --- | --- |
| Core SK | Independent RNG sets the fish trap's catch delay, earthquake timing and damage, strike countdowns, and the timing and size of meteor and razor waves. Several spawn methods also overwrite loaded counters, and earthquake incidents target the locally viewed map. | Route gameplay rolls through Verse's synchronized RNG. Restore saved countdowns, including a fish trap that is ready to catch, and keep the remaining wave count and nuclear aftermath across reload. Legacy storm saves without a count start with the original minimum count. The earthquake uses its own map. |
| Combat Extended | Each peer can choose different mortar aim error and shell impact positions from Unity RNG. CE smoke draws a new diffusion offset during every spawn, including snapshot reload. | Use the simulation RNG for mortar spread and the Gaussian shelling helper. Derive the smoke diffusion phase from the smoke thing's ID so the same cloud spreads on the same ticks after rejoin. |
| Common Sense | Wander jobs can receive different delays from Unity RNG in the mod's job postfix. | Roll the delay from the simulation RNG and test it in multiplayer play and reload with different local Unity states. |

The release build is deployed to Quicktest. All 199 Multiplayer tests passed, including 12 new regressions. Profile preflight found zero errors across 148 active packages and 209 mod DLLs, with 40 review items. Two-peer gameplay verification is pending.

Compare a save taken mid-event with a fresh two-peer join. Check the first strike or catch tick, the remaining meteor or razor waves, and a smoke cloud crossing the next diffusion boundary. Use different viewed maps for the earthquake and compare shell impacts after firing across maps.

Prioritize direct foreign RNG calls that assign gameplay fields, including methods installed as Harmony patches. Add audit evidence for random writes in `SpawnSetup` that overwrite serialized fields or initialize state later used by `Tick` or `TickRare`. The next review targets fish trap debug order registration, in-flight wreck initialization, and the direct gameplay RNG paths in Fertile Fields, Quarry, and Core SK incidents. The spawn review also found visual draws for Core SK pod and ship-part smoke cells, CE dropped-weapon rotation, and Dubs Bad Hygiene fan rotation and hot-tub caustics. Those call sites need targeted isolation that preserves base spawn behavior. Rimatomics' popped-core RNG builds an unused visual vector.

### Full colony test and short reloads

The full setup produced Desync-26 through Desync-35. The server's default desync handler requests a join point, which runs `SaveAndReload` on the host as part of a long event. The repeated asset unloads are consistent with that recovery path. Quicktest pauses at the desync and waits until an explicit rejoin to create a recovery point when needed.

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

The initial build passed 80 focused Multiplayer tests, including five checks for replay tracking. The latest host smoke run `2725/0` in the available log reported six passes and six skips. The CE cases lacked a turret fixture, and the drug-policy case lacked a chance-based precept.

### Pick Up And Haul command and delivery

**Place hauling test fixture** creates a colonist, one steel slag chunk, and a single-cell stockpile through a synchronized debug action on a paused map. The second player's test calls the installed mod's work scanner and the game's prioritized order entry. Both peers check one replay, the forced job and its targets, and reservations on the chunk and stockpile. The live check follows the same thing ID through the pawn inventory to its assigned cell. It reports pickup and unload timeouts separately and compares the live map tick, RNG, and ID counters. A paused test save allows the same startup state to be exercised after reconnect.

The production build passed and is deployed to Quicktest. All 163 focused Multiplayer tests passed, including seven new tests for the delivery checks. Profile preflight found zero errors and 40 review items. Two-peer results for the hauling fixture are pending. The next planned cases cover the no-unload branch for ordered jobs, a container that emits food loot, and a live CE turret burst, followed by Defensive Positions and Stargate.

### Full Quicktest suite

`Start-HSK-Host+Client.cmd --test-all` runs preflight, the gameplay audit, both offline projects, and the live suite on two clients. It prepares fixtures automatically, retains the existing smoke checks, and adds the loaded KPV, stocked crate, wreck salvage, and empty-inventory unload checks. The client requests a fresh Multiplayer join point and the live suite repeats with new fixtures. The report retains both phases and treats missing required results as incomplete. A failed initial phase remains in the combined result after recovery.

The launcher regressions cover matching and missing gameplay results, a failed rejoin check, stale launch tokens, offline failures, and preflight blocking startup. Running the complete offline assembly also exposed a shared test flag left by the presentation fixture. The fixtures now clear the flag around their own tests.

The production build is deployed to Quicktest. All 68 lab tests and 180 Multiplayer tests passed. The Multiplayer loopback fixture passed with local UDP enabled. Preflight reported zero errors and 40 review items. The gameplay audit covered 148 active packages and 209 DLLs and reported 1,215 determinism rows. The live phases still need their first two-peer run. Continue with Defensive Positions and Stargate coverage in the same full suite.

### Native Windows tooling

The Windows batch launchers now call the .NET lab tool for Quicktest, profile preparation, build staging, patch export, and log collection. The native edit stage matched the existing Multiplayer build fingerprint, and `Lab.cmd Build` compiled the pinned client successfully. All 69 lab tests passed with PowerShell directories removed from the test process search path, including the full-run launcher and role-specific save copy regressions.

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
