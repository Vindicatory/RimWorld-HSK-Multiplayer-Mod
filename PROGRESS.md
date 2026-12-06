# HSK Multiplayer status

Updated 2026-12-06. Quicktest supports co-op and reconnects. The next release milestone requires three fresh sessions that stay synchronized after unpausing. Setup and acceptance criteria are in the [README](README.md).

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Scenarios for inventoried direct HSK commands | 190 / 190 implemented | 0 |
| Registered commands with a historical paired pass | 185 / 643 verified | 458 |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Game run `10377-29243-29155` produced no new desync archive. Both peers reported 149 passes, one failure, and nine skips initially, then 151 passes and eight skips after reconnect. Hauling, container loot, turret, camp, and the host UI passed in both phases. The run reconfirmed 183 of 643 registered commands. Historical paired coverage remains 185 of 643.
- The initial CE loadout update picked stack 18867 on both peers for a two-unit order. The assertion expected fixture stack 18895. CE searches for any eligible stack matching the requested definition, and the trade fixture also supplied silver. Quicktest now checks a fresh job, definition, and count, with the actual stack ID retained in the paired evidence. The single-use apparel test skipped because its eight-cell search found no target. Both apparel cases now search to the verb's actual range.
- The current Release build is installed in Quicktest. It passed 311 Multiplayer tests and 94 lab tests. Preflight recorded zero errors and 41 review items across 148 packages and 209 DLLs. The optimizer audit still shows two allowed graphics options, 38 blocked classes, and one disabled legacy entry on both peers. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)
- Next, confirm the CE loadout and apparel cases in both phases. Repeat the manual colony and battle stress test beyond tick 23031. Seven other CE cases and the Dubs Bad Hygiene kick action still require suitable fixtures or definitions. [Test plan](COMMAND-TEST-PLAN.md)

## Latest desync and open evidence

- **Desync 58** followed manual colony and battle stress testing. At tick 23031 the traces agreed through entry 6209. Pawn 36099 had mood 0.4969875 on the host and 0.5209875 on the client. Only the client crossed the inspiration threshold and drew from map RNG. The mood difference was already visible at tick 23017. Its first cause is unknown. Mood interval diagnostics and the optimizer allowlist are deployed. A comparable extended run is pending.
- Both peers also logged a SeedsPlease exception at IL offset `0x00127`. The sowing toil accessed the map of a despawned plant after consuming seed. It now cancels before consumption if the target is unavailable. The reflection-only assembly warning and destroyed-reference save warnings remain unattributed.
- Earlier recurring paths include plant deterioration (57), the Performance Fish regional type index (56), and Geological Landforms graph loading during camp generation (55). The optimizer allowlist, disabled linked Fish lister replacements, and shared read access for landform graphs address those mechanisms. The latest run passed the prior plant divergence tick.

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
