# HSK Multiplayer work log

Updated 2026-12-04. See the [README](README.md) for launch commands, dependency pins, and milestone criteria.

## Current state

- Quicktest starts the host and client in parallel, joins automatically, and has supported a manual play session before intermittent desyncs. The stable-join milestone still requires three fresh successful sessions.
- The Core_SK override isolates RNG in verified presentation methods, including `SK_Motes.ThrowSmoke`. The deployed Quicktest build used for the reports below includes that override.
- The profile audit scans the prepared host's active mods. The Quicktest baseline covered 148 active packages and 209 mod DLLs and produced 57,780 candidate paths. The report is at `.lab/r/HSK-quicktest/rng-audit.tsv` after running `lab\Audit-Rng.cmd` from the repository root. Candidate rows require review before patching.
- The ranked report surfaced `AIRobot.MoteThrowHelper.ThrowBatteryXYZ` in Misc Robots. It reaches `Verse.Rand` from the recharge station tick and references `ShouldSpawnMotesAt`. Review this as a possible presentation RNG leak.
- Keep `.lab/` at the repository root. It holds the prepared profiles, saves, logs, and upstream checkouts. Use the two root launchers for manual sessions.
- The profile audit and the 15 lab tests passed on December 4 without starting RimWorld. The lab tests ran directly through NUnit because VSTest timed out connecting to its test host in the Codex sandbox.

## Latest desync evidence

Reports are from the December 4 Quicktest runs in `.lab/r/HSK-quicktest/Client/MpDesyncs/`. Archive identifiers may be reused by future runs.

| Report | First differing tick | Observation |
| --- | ---: | --- |
| Desync-13 | 3607 | Both peers entered the same synchronized ordered-job method with matching RNG state. Only the host reached the Pick Up And Haul inventory check and allocated a job ID after the new job started and its first toil ended or failed. |
| Desync-14 | 4125 | The same ordered-job path diverged in the opposite direction. Only the client reached the additional unload check. Pick Up And Haul allocates the job before checking whether to enqueue it. Capture which job and toil first end or fail before attributing the divergence to that allocation. |
| Desync-15 | 5878 | A different KPV instance, `Turret_KPV34803`, repeated the target search on the client versus the turret-top update on the host. The RNG state was identical at the first differing trace. |
| Desync-16 | 7023 | After matching traces through the rhino health tick, the client traced an update for the same KPV while the host's next traced call applied plant damage. The host was already two RNG draws ahead at that recorded call. This archive alone does not establish where those draws occurred. |

The latest connection again matched the game version, mod list, and mod files. The installed loader excludes Dubs Mint Minimap and Multiplayer's own config from comparison. The current client-only RimThemesLite config contains menu particle and video settings. The compared HugsLib settings match. There is no confirmed link from the warning to the simulation failures.

### Earlier reports

| Report | First differing tick | Observation |
| --- | ---: | --- |
| Desync-09 | 18741 | Anomaly monolith migration spent an extra RNG draw on the host in `LargeBuildingCellFinder.TryFindCell`. Check the candidate lists and the shared per-tick cache. |
| Desync-10 | 19225 | Both peers accepted the same ordered job. The client then searched for a new job and Pick Up And Haul created an unload job. Find the first difference in job termination. |
| Desync-11 | 22866 | The client searched for a target for `Turret_KPV39120`. The host trace showed the turret-top update at that point. |
| Desync-12 | 24406 | The same turret fired a projectile on the client while the host trace showed the turret-top update. Both turret reports started with matching RNG state at the first differing traced call. |

## Next work

1. Review high-priority audit rows across the active profile, starting with short visual and audio paths that depend on local state. Follow calls that also affect gameplay before approving any RNG isolation.
2. Reuse the presentation RNG scope for verified effects across mods. For each fix, add a regression test that checks restoration of the simulation RNG.
3. Trace the shared Combat Extended turret logic before target selection and firing. Compare target, operator, warmup, and cooldown across peers. Use the KPV reports as reproduction cases and verify the resulting behavior after reconnect.
4. Trace the synchronized ordered-job path around job start and the first toil's end or fail condition on both peers. Include job and target identities and the resulting queue before the Pick Up And Haul unload check.
