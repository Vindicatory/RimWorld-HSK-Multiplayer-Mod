# HSK Multiplayer status

Updated 2026-12-06. Quicktest supports co-op and reconnects. The next release milestone requires three fresh sessions that stay synchronized after unpausing. Setup and acceptance criteria are in the [README](README.md).

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Commands with scenarios in the previous HSK inventory | 190 / 190 implemented | 0 |
| New Work Tab and Extended Loadout commands | 7 / 7 implemented, 0 / 7 verified on both peers | 7 to verify |
| Registered commands with a historical paired pass, before the new registrations | 185 / 643 verified | 458 |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Run `27044-993-27061` reported 150 passes and nine skips initially, then 151 passes and eight skips after reconnect, with zero failures. CE loadout pickup, apparel, and the host UI passed. The run reconfirmed 182 of 643 commands. Seven CE cases and the Dubs Bad Hygiene kick action still require fixtures or active definitions. Rimatomics panel trade was skipped initially and passed after reconnect.
- Work Tab now replays whole-day and hourly edits for work types and individual tasks, as well as the manual-priorities toggle. The local preset menu is disabled during co-op because it can replace a pawn's live priority tracker with a peer-local preset. Extended Loadout now replays both of its replacement picker handlers and rebuilds combined requirements. Two new `--test-all` scenarios exercise these handlers.
- Quicktest has the new Release build. It passed 314 Multiplayer tests and 95 lab tests. Preflight recorded zero errors and 41 review items across 148 packages and 209 DLLs. The static audit reports six While You're Up paths that read render frames or current game speed.
- Next, run `--test-all` to verify Work and Assign on both peers and refresh the registry. Repeat manual colony and battle stress past tick 33813, including regular Pick Up And Haul. [Test plan](COMMAND-TEST-PLAN.md)

## Latest desync and open evidence

- **Desync 59** occurred after the suite during manual play. At tick 33783, trace entry 98 starts from matching RNG and allocation state. The client continues While You're Up storage selection for pawn 28851 while the host has moved to a hediff check. The first differing candidate remains unknown. Multiplayer removes all hooks owned by While You're Up because its hauling decisions use local render frames, transient caches, and game speed. Regular Pick Up And Haul keeps its own hooks.
- Both peers reported an unresolved Work Tab priority tracker pawn reference for `Thing_Alien_Nova774` during load. The stale reference's origin remains open. Desync 58 first showed a mood difference before the client drew inspiration RNG. Mood diagnostics and the optimizer allowlist are deployed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
