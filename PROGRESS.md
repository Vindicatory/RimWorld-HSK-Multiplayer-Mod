# HSK Multiplayer status

Updated 2026-12-06. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with a paired pass before and after rejoin | 278 / 650 verified | 372 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Additional Multiplayer colony-management batch | 45 / 45 have scenarios | 45 awaiting a paired pass |
| Remaining synchronized base-game and DLC settings | 63 / 63 have scenarios | 63 awaiting a paired pass |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- The full suite includes all 63 synchronized settings from the remaining settings list. The latest 31 cover drug policies, auto-slaughter, dryads, automation, Biotech and Anomaly. Together with the preceding 45 colony-management registrations, 108 of the 372 unverified registrations have new scenarios. The other 264 are outside these batches. [Scenario groups](COMMAND-TEST-PLAN.md#synchronized-settings)
- Run `1803-4265-12690` completed both phases with 203/205 passes, 2/1 failures, and 3/2 skips. It confirmed self-cast replay before and after rejoin. Snap Out recovery checks passed without the earlier toil errors, and the host inspector retained its theme and tabs.
- Ritual ability replay resolved the caster on both peers and then failed to open a dialog because the native target had no map. Replay now checks the native target without advancing RNG. The scenario places a ritual spot and verifies session creation and cancellation.
- Planting test orders produced more than 160 repeated job-start warnings per peer. Planting placement, confirmation, and cancellation now synchronize, with validity and stack-size checks when orders replay. Quicktest clears its planting orders before live checks. Portal loading now checks whether the passage is enterable. Pawn transfer now registers ideologies for save references and checks their identity on both peers.
- The CE turret reload command started a job in the initial phase and timed out. It passed after rejoin. The rejoin hauler was incapacitated by crush damage. The next paired run records the reload toil, pathing, and ammo state, plus the injury cell and roof. The faction-creation case requires a multifaction session. [Test plan](COMMAND-TEST-PLAN.md)
- The build covering all 63 settings is installed in Quicktest. All 319 Multiplayer tests and 97 Lab tests passed. Preflight found zero errors across 148 active packages.
- A reported manual stress session with fires and workstations lasted an in-game day without a desync. The first [closed co-op playtest](README.md#closed-co-op-playtest) focuses on one shared colony on two PCs, continued play after reload, and recovery if a desync occurs.
- The compatibility inventory now records paired results for work priorities, loadouts, defensive positions, hygiene, reactor controls, hospitality, and other Quicktest scenarios. [Package evidence](MOD-COMPATIBILITY.md#packages-with-compatibility-evidence)

## Latest desync and open evidence

- No new archive followed the latest run. **Desync 59** first differed at tick 33783, where the client continued While You're Up's storage selection while the host proceeded to a hediff check. Removal of the mod's hooks was confirmed, and three manual battle spawns produced matching peer fingerprints.
- Both peers still log a reflection-only dependency warning during startup. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
