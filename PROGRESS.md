# HSK Multiplayer status

Updated 2026-12-07. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with matching assertions before and after rejoin | 372 / 651 verified in retained peer evidence | 279 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Additional Multiplayer colony-management batch | 45 / 45 implemented, 35 / 45 verified | 10 awaiting matching assertions |
| Synchronized base-game and DLC settings | 63 / 63 implemented and verified | 0 against this batch |
| Building ownership, animal controls, matching zones and gear actions | 22 / 22 have scenarios | 22 awaiting a paired pass |
| Cargo, caravan and world interface actions | 17 / 17 have scenarios | 17 awaiting a paired pass |
| DLC device and pawn care actions | 20 / 20 have scenarios | 20 awaiting a paired pass |
| Facility, storage and growing-zone actions | 15 / 15 have scenarios | 15 awaiting a paired pass |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Four batches add scenarios for 74 of the 279 pending registrations. Another 205 fall outside these batches. [Map actions](COMMAND-TEST-PLAN.md#map-actions) [Cargo and caravan actions](COMMAND-TEST-PLAN.md#cargo-and-caravan-actions) [DLC device actions](COMMAND-TEST-PLAN.md#dlc-device-actions) [Facility actions](COMMAND-TEST-PLAN.md#facility-actions)
- Run `25807-30466-3176` lost its final report after both games hit RimWorld's logging limit. Matching assertions from attempts 0 and 2 and their four retained inventories verify 372/651 registrations, including all 63 settings. Twelve of 15 colony-management scenarios passed on both peers in both phases. Native work priority and bed unassignment failed, and research had no available project. Quicktest now reopens logging when the limit is reached. [Scenario groups](COMMAND-TEST-PLAN.md#synchronized-settings)
- Ritual replay now resolves the exact confirmation overload. Bed unassignment reads the live assignment view, planting cancellation preserves its synchronized call boundary, and the work-priority check reads the native value alongside separate Work Tab tests. Recheck these actions in the next paired run.
- CE turret reload no longer resolves the interaction cell while rebuilding toils before map spawn. Quicktest stops fixture jobs before discarding their targets and retires unused faction-test pawns before saving.
- The facility action build is installed in Quicktest. All 323 Multiplayer tests passed, and preflight found zero errors across 148 packages.
- A reported manual stress session with fires and workstations lasted an in-game day without a desync. The first [closed co-op playtest](README.md#closed-co-op-playtest) focuses on one shared colony on two PCs, continued play after reload, and recovery if a desync occurs.
- The compatibility inventory now records paired results for work priorities, loadouts, defensive positions, hygiene, reactor controls, hospitality, and other Quicktest scenarios. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence)

## Latest desync and open evidence

- **Desyncs 60 and 61** first differed at ticks 10972 and 24893. The same CE stabilization fixture entered a new cell on one peer while the other proceeded to its health tick. Quicktest now clears the synthetic wound and its outstanding jobs before the live phase. The cause of the earlier movement difference remains open. The next archives record positions, destinations and remaining movement cost before cell entry.
- Both peers still log the reflection-only dependency warning during startup. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
