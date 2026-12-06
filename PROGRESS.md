# HSK Multiplayer status

Updated 2026-12-06. Quicktest supports co-op and reconnects. The next release milestone requires three fresh sessions that stay synchronized after unpausing. Setup and acceptance criteria are in the [README](README.md).

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with a paired pass before and after rejoin | 249 / 650 verified | 401 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `29762-29023-26161` completed both phases with 182/184 passes, 16 failures in each phase, and 9/7 skips. It confirmed 57 more player command registrations across both peers and phases. Trade execution, caravan departure and splitting, quest selection, styling and several DLC cases passed. The previous CE autoloader fixture no longer blocked rejoin.
- Caravan reform selected the other colonists along with its designated traveler, leaving later tests without their pawns. The planning case then left the map paused at ticks 752/753. The reform scenario now checks its passenger list and the rest of the colony, the suite retires newly leaked sessions before live checks, and Multiplayer can reconstruct saved caravan and transporter sessions.
- Host-only debug commands now implement fixture setup and cleanup. The CIWS case resolves shadowed properties, the CE attachment has a build cost, and the world registration case uses distinct pawns and an initialized world object. The preflight audit checks the save constructor of every concrete Multiplayer session type.
- Quicktest has the new build. Preflight found two missing constructors in the previous binary and zero errors in the replacement, with 41 review items. All 96 Lab tests and 315 Multiplayer tests passed.
- Next paired run should verify the caravan cases, resumed map ticks and live jobs after rejoin. The initial dialog cases skipped because a dialog was open and passed after rejoin. The faction-creation case requires a multifaction session. [Test plan](COMMAND-TEST-PLAN.md)

## Latest desync and open evidence

- No new archive followed the latest run. In the preceding session, three manual battle spawns produced matching peer fingerprints, including RNG and ID state. Both logs confirm removal of While You're Up hooks on 21 targets. **Desync 59** first differed at tick 33783, where the client continued that mod's storage selection while the host proceeded to a hediff check. An extended manual stress retest is pending.
- The startup reflection-only dependency warning still appears on both peers without the missing assembly name or a managed stack. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
