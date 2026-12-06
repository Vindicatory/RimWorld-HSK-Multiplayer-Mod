# HSK Multiplayer status

Updated 2026-12-06. Quicktest supports co-op and reconnects. The next release milestone requires three fresh sessions that stay synchronized after unpausing. Setup and acceptance criteria are in the [README](README.md).

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with a paired pass before and after rejoin | 192 / 650 verified | 458 |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios, 0 / 20 newly verified | 20 to verify |
| Multiplayer registrations in the remaining batch | 26 / 71 have new scenarios, 0 / 26 newly verified | 45 outside the new batch, 26 to verify |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `19001-11850-6848` passed both Work Tab and Extended Loadout scenarios in both phases. It recorded 153 passes with eight skips initially, then 150 passes, one failure and ten skips after rejoin. Both peers failed to find a safe turret target before issuing a shot, which also skipped reload. The salvage order replayed on both peers. Its live check skipped when the worker became incapacitated.
- Quicktest reserves a clear firing lane with the turret footprint before placing other fixtures and retries when pawns temporarily block the shot. The salvage timeout now records the worker's main health conditions. The next paired run should exercise turret burst, reload and salvage after rejoin.
- The updated Quicktest build and hidden fixture definitions are installed. The build passed 315 Multiplayer tests and 95 Lab tests. Profile preflight reported zero errors and 41 review items.
- The new suite covers the 20 priority gaps. Hidden definitions enable the CE autoloader and legacy hygiene actions. Snap Out records the real job-driver and helper calls. The first Multiplayer batch covers 26 registrations across colony settings, stockpile filters, and caravan planning. The last registry still has 367 unverified entries attributed to RimWorld. Next, verify the new scenarios in both phases, then expand the trade and transport session scenarios. [Test plan](COMMAND-TEST-PLAN.md)

## Latest desync and open evidence

- No new archive followed the latest run. Both logs confirm removal of While You're Up hooks on 21 targets. **Desync 59** first differed at tick 33783, where the client continued that mod's storage selection while the host proceeded to a hediff check. An extended manual stress retest is pending.
- The startup reflection-only dependency warning still appears on both peers without the missing assembly name or a managed stack. The previous Work Tab stale tracker warning did not recur. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
