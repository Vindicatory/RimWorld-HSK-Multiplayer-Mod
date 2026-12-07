# HSK Multiplayer status

Updated 2026-12-08. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with matching assertions before and after rejoin | 610 / 652 verified across retained reports | 42 against the last recorded registry |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Additional Multiplayer colony-management batch | 45 / 45 implemented, 35 / 45 verified | 10 awaiting matching assertions |
| Synchronized base-game and DLC settings | 63 / 63 implemented and verified | 0 against this batch |
| Building ownership, animal controls, matching zones and gear actions | 22 / 22 have scenarios, 14 verified | 8 awaiting a paired pass |
| Cargo, caravan and world interface actions | 17 / 17 have scenarios and are verified | 0 |
| DLC device and pawn care actions | 20 / 20 have scenarios, 19 passed in the latest run | 1 for a complete paired pass |
| Facility, storage and growing-zone actions | 15 / 15 have scenarios, 14 passed in the latest run | 1 for a complete paired pass |
| Pawn orders, treatment and containment | 27 / 27 have scenarios, 16 passed in the latest run | 11 for a complete paired pass |
| Colony utility and equipment controls | 21 / 21 have scenarios, 14 passed in the latest run | 7 for a complete paired pass, including the new Mint Menu command |
| Caravan roster, cargo, banishment and settlement interactions | 11 / 11 have scenarios, 10 paired-verified | Trade request needs a paired pass |
| Settlement lifecycle | 3 / 3 have scenarios, 3 paired-verified | 0 |
| Royalty, monument markers and targeted orders | 15 / 15 have scenarios, 13 paired-verified | 2 awaiting a paired pass |
| Choice letters and ritual role assignments | 21 / 21 have scenarios, 11 paired-verified | 10 awaiting a paired pass |
| Mechanitor controls, treatment and ritual interactions | 16 / 16 have scenarios, 10 paired-verified | 6 awaiting a paired pass |
| Royal permits, transport, construction styles and bestowing | 21 / 21 have scenarios, 15 paired-verified | 6 awaiting a paired pass |
| Targeted orders, festivals and ideology changes | 18 / 18 have scenarios, 0 / 18 paired-verified | 18 awaiting a paired pass |
| Colony menus, shuttle loading and special abilities | 16 / 16 have scenarios, 0 / 16 paired-verified | 16 awaiting a paired pass |
| Ship commands, settlement attack, Anomaly selection and planting | 6 / 6 have scenarios, 0 / 6 paired-verified | 6 awaiting a paired pass |
| Host and client edits on two settings targets | 43 / 43 scenarios implemented, 0 / 43 paired-verified | 43 awaiting a paired pass |
| Pawn orders, targeted items, and dialogue replay | 22 / 22 new scenarios implemented, 0 / 22 paired-verified | 22 awaiting a paired pass. Eight existing scenarios also have revised setup. |
| Remaining identified commands in the standard HSK profile | 3 / 3 registrations have scenarios, 0 / 3 paired-verified | 0 without a scenario in this batch; all 3 await a paired pass |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `18705-15673-5151` finished both phases after recovering from desync 67. Initial results were 518 passed, 11 failed and 30 skipped. After rejoin, 520 passed, 8 failed and 31 skipped. It verified 606/652 registrations on both peers in both phases. Corpse deactivation, the Snap Out live check and empty settlement passed in both phases.
- Run `24887-8518-2682` stopped during fixture setup on both peers. Humanoid Alien Races tried to copy missing add-on appearance lists when building the Unnatural Corpse fixture. The compatibility patch handles missing variants and colors at the copy site. The fixture reproduces missing appearance data, and offline regressions cover both list types.
- Quicktest now publishes results directly to the launcher. The latest changes fix missing ritual handlers, stale session references, assignment-free ritual cleanup, jobless path failure, trade goodwill assertions, and the deadline for a reload already in progress. The embryo cancellation check records the exact bill IDs and clears the test bill during cleanup. [Test plan](COMMAND-TEST-PLAN.md#targeted-orders-festivals-and-ideology-changes)
- Quicktest includes 43 scenarios for alternating edits on separate targets and 22 scenarios for pawn orders, targeted items, and dialogue replay. Prisoner orders use an enclosed cell and carry orders stage the exact passenger before sending. Targeted items send the issuing pawn with the target. All 338 offline Multiplayer tests passed, and the deployed Quicktest profile passed preflight with zero errors. Both batches await their first paired run. [Test plan](COMMAND-TEST-PLAN.md#pawn-orders-targeted-items-and-dialogue-replay)
- The three remaining identified registrations have ten scenarios covering Quarry assignment and nine kinds of static cast orders. All 338 offline Multiplayer tests passed, and the deployed Quicktest profile passed preflight with zero errors. [Test plan](COMMAND-TEST-PLAN.md#quarry-assignment-and-static-cast-orders)
- The launcher counted rows from the previous game before Unity opened the new logs. The new run never exceeded that count, so the launcher timed out while both peers were still playing. Progress is now scoped to the current run and can use readiness and reconnect markers. The launcher can recover paired results after closing. [Quicktest options](README.md#run-the-full-quicktest-suite)
- Run `18705-15673-5151` saved 517 paired scenario passes. The earlier fingerprint changed when the game rewrote settings. Pass history now carries across builds and settings changes. A full `--test-all` updates passes and failures. Runs with `--skip-passed` add newly paired passes. The retained reports supply 519 passes, of which 75/84 reviewed independent scenarios are eligible for reuse. [Quicktest options](README.md#run-the-full-quicktest-suite)
- All 115 lab and 348 Multiplayer offline tests passed. The updated Quicktest profile passed preflight with zero errors. The real report history still yields 75 eligible skips after deployment.
- The active Dubs Mint Menus crop setter was absent from the runtime registry. The build registers it, the audit detects its custom sync annotation, and Quicktest exercises both crop menus. Cleanup now registers ovum donors through `AddSource` and stops retired pawns' paths. Live checks use the map clock, with a session deadline if that clock stalls. The priority-work check follows native interruptibility and compares job IDs. The embryo cancellation check now reports the bill, target and spawn state separately. [Test plan](COMMAND-TEST-PLAN.md#colony-utility-and-equipment-controls)
- The 63 settings passed in both phases of run `25807-30466-3176`. That run hit RimWorld's logging limit before the summary could be written. Quicktest now reopens logging when it reaches that limit. [Scenario groups](COMMAND-TEST-PLAN.md#synchronized-settings)
- CE turret reload no longer resolves the interaction cell while rebuilding toils before map spawn. Quicktest stops fixture jobs before discarding their targets and retires unused faction-test pawns before saving.
- A reported manual stress session with fires and workstations lasted an in-game day without a desync. The first [closed co-op playtest](README.md#closed-co-op-playtest) focuses on one shared colony on two PCs, continued play after reload, and recovery if a desync occurs.
- The compatibility inventory now records paired results for work priorities, loadouts, defensive positions, hygiene, reactor controls, hospitality, and other Quicktest scenarios. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence)

## Latest desync and open evidence

- **Desync 67**, last valid tick 8233. Ritual setup matched through tick 8256. At 8272 only the client allocated a session ID when opening the festival dialog. Ritual and ritual-ability commands now create the shared session before passing other windows to the local window stack, and Quicktest logs the ritual and any existing session. The exact host-side path is still unconfirmed. The risk occurs when opening a ritual and its frequency in regular play is uncertain.
- **Desyncs 65 and 66**, last valid ticks 16627 and 41950. A test ship continued counting down after cancellation and entered `ShipCountdown.CountdownEnded` with different peer RNG states. The expiry now uses the shared world RNG, and Quicktest holds its test countdown until synchronized cancellation. The gameplay risk is limited to ship launches.
- **Desync 64**, last valid tick 13204. After a new settlement map generated, cleanup found the client one Thing ID ahead with matching RNG and call stacks. All 338 map and generation-step ID ranges matched in the latest paired run, and empty settlement passed in both phases. The allocation remains unidentified. New map generation is the trigger, with frequency uncertain.
- **Desync 62**, tick 12280. Both peers ended the same Combat Extended fixture reload as incomplete. Host then issued `LayDown` and client wandered. Core SK allocated one discarded medical job inside its refuel throttle before the real job selection. Multiplayer now limits that probe to the two intended refuel scanners. The audit flags `NonScanJob` calls used only as null checks. The exact sequence looks unlikely in ordinary play because it used command-only workers and supplies. The reason for the different bed result remains open.
- **Desyncs 60 and 61** first differed at ticks 10972 and 24893. The same CE stabilization fixture entered a new cell on one peer while the other proceeded to its health tick. Quicktest now clears the synthetic wound and its outstanding jobs before the live phase. The cause of the earlier movement difference remains open. The next archives record positions, destinations and remaining movement cost before cell entry.
- Both peers still log the reflection-only dependency warning during startup. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
