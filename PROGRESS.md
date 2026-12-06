# HSK Multiplayer status

Updated 2026-12-06. Quicktest supports co-op and reconnects. The next release milestone requires three fresh sessions that stay synchronized after unpausing. Setup and acceptance criteria are in the [README](README.md).

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with a paired pass before and after rejoin | 192 / 650 verified | 458 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario, 71 to verify across both phases |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `27276-19830-2014` had 176 passes, six skips and zero failures on both peers in the initial phase. The 26 previous Multiplayer registrations passed their initial cases. Reloading the colony logged CE autoloader job exceptions, then both peers failed to clear that fixture for the rejoin phase. The suite now retires the autoloader and its turret while still paused, and teardown resolves ammunition from live components.
- Snap Out's recovery and safety fixtures now use separate rooms. RimWorld excludes owners of multiple occupied beds in the same barracks from the owned-room lookup.
- The final 45 Multiplayer registrations have scenarios covering trade, transport, caravan sessions, dialogs, world registration, DLC controls, portal and ritual sessions, travel menus, CE controls, and faction creation. The faction-creation case requires a multifaction session. Next, run the normal suite through rejoin, then verify faction creation in a multifaction session. [Test plan](COMMAND-TEST-PLAN.md)
- The new build and fixture definitions are installed in Quicktest. The offline suites passed 315 Multiplayer tests and 95 Lab tests. Profile preflight recorded zero errors and 41 review items.

## Latest desync and open evidence

- No new archive followed the latest run. Both logs confirm removal of While You're Up hooks on 21 targets. **Desync 59** first differed at tick 33783, where the client continued that mod's storage selection while the host proceeded to a hediff check. An extended manual stress retest is pending.
- The startup reflection-only dependency warning still appears on both peers without the missing assembly name or a managed stack. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
