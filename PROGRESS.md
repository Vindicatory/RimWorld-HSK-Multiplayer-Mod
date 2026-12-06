# HSK Multiplayer status

Updated 2026-12-07. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with matching assertions before and after rejoin | 439 / 651 verified across retained reports | 212 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Additional Multiplayer colony-management batch | 45 / 45 implemented, 35 / 45 verified | 10 awaiting matching assertions |
| Synchronized base-game and DLC settings | 63 / 63 implemented and verified | 0 against this batch |
| Building ownership, animal controls, matching zones and gear actions | 22 / 22 have scenarios, 14 verified | 8 awaiting a paired pass |
| Cargo, caravan and world interface actions | 17 / 17 have scenarios and are verified | 0 |
| DLC device and pawn care actions | 20 / 20 have scenarios, 17 verified | 3 awaiting a paired pass |
| Facility, storage and growing-zone actions | 15 / 15 have scenarios, 12 verified | 3 awaiting a paired pass |
| Pawn orders, treatment and containment | 27 / 27 have scenarios | 27 awaiting a paired pass |
| Colony utility and equipment controls | 20 / 20 have scenarios | 20 awaiting a paired pass |
| Caravan roster, cargo, banishment and settlement interactions | 11 / 11 have scenarios | 11 awaiting a paired pass |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- The seven recent batches cover 132 registrations. Of the 212 remaining in the retained paired reports, 72 have a scenario in these batches and 140 fall outside them. [Test plan](COMMAND-TEST-PLAN.md#caravan-roster-and-settlement-actions)
- Caravan replay now accepts the unused null pawn capture when discarding an item and the optional filters when opening trade. The new cargo and trade scenarios exercise both paths.
- Run `9322-25817-28853` verified 433/651 registrations before and after rejoin. The final phase had eight failures. Quicktest now observes the outer planting command, reads the effective work priority, allows the vat effect to expire on its normal tick, and verifies the exact union of cells when a beacon creates multiple zones. The assignment tests send the registered unassignment handler explicitly. Trap, fuel, firefoam and assignment cases still need a paired retest.
- The 63 settings passed in both phases of run `25807-30466-3176`. That run hit RimWorld's logging limit before the summary could be written. Quicktest now reopens logging when it reaches that limit. [Scenario groups](COMMAND-TEST-PLAN.md#synchronized-settings)
- CE turret reload no longer resolves the interaction cell while rebuilding toils before map spawn. Quicktest stops fixture jobs before discarding their targets and retires unused faction-test pawns before saving.
- The caravan build passed all 327 Multiplayer tests and awaits deployment after both RimWorld windows close. The installed work-giver build passed 327 Multiplayer tests, 99 lab tests and preflight across 148 packages.
- A reported manual stress session with fires and workstations lasted an in-game day without a desync. The first [closed co-op playtest](README.md#closed-co-op-playtest) focuses on one shared colony on two PCs, continued play after reload, and recovery if a desync occurs.
- The compatibility inventory now records paired results for work priorities, loadouts, defensive positions, hygiene, reactor controls, hospitality, and other Quicktest scenarios. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence)

## Latest desync and open evidence

- **Desync 62**, tick 12280. Both peers ended the same Combat Extended fixture reload as incomplete. Host then issued `LayDown` and client wandered. Core SK allocated one discarded medical job inside its refuel throttle before the real job selection. Multiplayer now limits that probe to the two intended refuel scanners. Quicktest retires the command-only workers and supplies before live checks. The audit flags `NonScanJob` calls used only as null checks. The reason for the different bed result remains open.
- **Desyncs 60 and 61** first differed at ticks 10972 and 24893. The same CE stabilization fixture entered a new cell on one peer while the other proceeded to its health tick. Quicktest now clears the synthetic wound and its outstanding jobs before the live phase. The cause of the earlier movement difference remains open. The next archives record positions, destinations and remaining movement cost before cell entry.
- Both peers still log the reflection-only dependency warning during startup. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
