# HSK Multiplayer status

Updated 2026-12-06. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with a paired pass before and after rejoin | 277 / 650 verified | 373 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `12022-9397-12596` completed both phases with 202/204 passes, 3/2 failures, and 3/2 skips. It confirmed 28 more registrations. Caravan reform and planning, transport loading, world registration, container opening, wreck salvage, and the CE burst case passed in both phases. Map ticks and live jobs continued after the planned rejoin.
- Self-cast and ritual ability replay failed on both peers in both phases. Ability lookup now refreshes an invalidated tracker cache, and verb decoding consumes the sent ID even if the owner cannot be resolved. Snap Out recovery runs its effects when the toil starts and safety jobs can rebuild without querying rooms during load.
- The CE turret reload command replayed but timed out initially and passed after rejoin. The test now waits for CE's own reload eligibility after firing. The next paired run should verify both ability cases, Snap Out job restoration, and the reload path. The faction-creation case requires a multifaction session. [Test plan](COMMAND-TEST-PLAN.md)
- The updated build is installed in Quicktest. All 318 Multiplayer tests and 96 Lab tests passed. Preflight found zero errors and 41 review items.
- A reported manual stress session with fires and workstations lasted an in-game day without a desync. The first [closed co-op playtest](README.md#closed-co-op-playtest) focuses on one shared colony on two PCs, continued play after reload, and recovery if a desync occurs.
- The compatibility inventory now records paired results for work priorities, loadouts, defensive positions, hygiene, reactor controls, hospitality, and other Quicktest scenarios. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence)

## Latest desync and open evidence

- No new archive followed the latest run. **Desync 59** first differed at tick 33783, where the client continued While You're Up's storage selection while the host proceeded to a hediff check. Removal of the mod's hooks was confirmed, and three manual battle spawns produced matching peer fingerprints.
- Both peers still log a reflection-only dependency warning during startup and missing ideology references in the synthetic world-pawn transfer. The faction-creation workflow and Desync 58's earlier mood difference remain to be verified. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
