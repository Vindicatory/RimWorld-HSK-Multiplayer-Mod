# HSK Multiplayer status

Updated 2026-12-09. Estimated project readiness is 60%, with combat and recovery as the current milestone. The closed alpha checks longer sessions and recovery on separate PCs. [Release milestones](README.md#project-progress)

| Scope | Current | Remaining |
| --- | ---: | ---: |
| Named HSK commands in the test plan | 197 / 197 have scenarios | 0 against the current plan |
| Work Tab and Extended Loadout regressions | 7 / 7 verified on both peers | 0 |
| Player registrations with matching assertions before and after rejoin | 646 / 653 verified across retained reports | 7 awaiting their first paired pass |
| Targeted Combat Extended, Dubs Bad Hygiene, Snap Out and shared filter gaps | 20 / 20 have scenarios | Paired rejoin verification pending |
| Multiplayer registrations in the backlog | 71 / 71 have scenarios | 0 without a scenario |
| Additional Multiplayer colony-management batch | 45 / 45 implemented, 35 / 45 verified | 10 awaiting matching assertions |
| Synchronized base-game and DLC settings | 63 / 63 implemented and verified | 0 against this batch |
| Building ownership, animal controls, matching zones and gear actions | 22 / 22 have scenarios, 14 verified | 8 awaiting a paired pass |
| Cargo, caravan and world interface actions | 17 / 17 have scenarios and are verified | 0 |
| DLC device and pawn care actions | 20 / 20 have scenarios, 19 passed in the latest run | 1 for a complete paired pass |
| Facility, storage and growing-zone actions | 15 / 15 have scenarios, 14 passed in the latest run | 1 for a complete paired pass |
| Pawn orders, treatment and containment | 27 / 27 have scenarios, 16 passed in the latest run | 11 for a complete paired pass |
| Colony utility and equipment controls | 21 / 21 have scenarios, 14 passed in the latest run | 7 for a complete paired pass, including the new Mint Menu command |
| Caravan roster, cargo, banishment and settlement interactions | 11 / 11 have scenarios, 10 paired-verified | Trade request needs a paired pass |
| Settlement lifecycle | 3 / 3 have scenarios, 3 paired-verified | 0 |
| Royalty, monument markers and targeted orders | 15 / 15 have scenarios, 13 paired-verified | 2 awaiting a paired pass |
| Choice letters and ritual role assignments | 21 / 21 have scenarios, 11 paired-verified | 10 awaiting a paired pass |
| Mechanitor controls, treatment and ritual interactions | 16 / 16 have scenarios, 10 paired-verified | 6 awaiting a paired pass |
| Royal permits, transport, construction styles and bestowing | 21 / 21 have scenarios, 15 paired-verified | 6 awaiting a paired pass |
| Targeted orders, festivals and ideology changes | 18 / 18 have scenarios, 0 / 18 paired-verified | 18 awaiting a paired pass |
| Colony menus, shuttle loading and special abilities | 16 / 16 have scenarios, 0 / 16 paired-verified | 16 awaiting a paired pass |
| Ship commands, settlement attack, Anomaly selection and planting | 6 / 6 have scenarios, 0 / 6 paired-verified | 6 awaiting a paired pass |
| Host and client edits on two settings targets | 43 / 43 scenarios implemented, 0 / 43 paired-verified | 43 awaiting a paired pass |
| Pawn orders, targeted items, and dialogue replay | 22 / 22 new scenarios implemented, 0 / 22 paired-verified | 22 awaiting a paired pass. Eight existing scenarios also have revised setup. |
| Remaining identified commands in the standard HSK profile | 3 / 3 registrations have scenarios, 0 / 3 paired-verified | 0 without a scenario in this batch; all 3 await a paired pass |
| Performance Optimizer classes in the pinned DLL | 40 / 40 reviewed | 0 |

## Latest verification

- Full run `16720-5415-4279` completed both phases with zero desyncs. The initial phase reported 557 passes, two failures and one block. After rejoin it reported 557 passes and three blocks. All three node-tree cases passed in both phases. The run verified 644/653 player registrations in both phases. Cumulative coverage remains 646/653, with seven awaiting a first paired pass.
- Work Tab, ideology ownership and removed-map save warnings did not recur. The remaining ritual pawn references appeared while applying the reformation draft. Ideology fragments now retain only ritual participants and targets that the receiving multiplayer object directory can resolve. Full snapshots still validate references against the objects they save.
- Both carry-to-bed cases failed on the original setup and passed on the replacement setup. They now use a dedicated bed and clear its reservations during synchronized preparation. Lance fixtures now use separate adjacent targets. Anima linking reserves the full grass count and a clear route before creating the fixture. The exact reason for the original carry-job rejection remains open.
- The deployed build passed 407 Multiplayer tests offline. The reformation and fixture changes await paired verification. The earlier tribal chief generation failure remains open.

## Latest desync and open evidence

- **78**, same Steam-hosted session as 74–77. At tick 94067 both peers had the same RNG and next Thing ID. Pawn 538's busy stance expired on the client and triggered an immediate melee attack on an emu. The host proceeded to the pawn's health tick. Waiting pawns in Multiplayer now use the regular four-tick attack scan without a second scan from the stance-change notification. The reason for the original stance or target difference remains open. Manual traces now include stance timing, stun and wait scans. The trigger is plausible in ordinary close combat after a cooldown.
- **74**, Steam host and local windowed client. At tick 19107, both peers had matching RNG and Thing IDs immediately before pawn 529 entered a cell and made filth rolls on the host alone. The reason for the movement difference is open. Ordinary walking can expose it. The archive now samples path progress for player pawns in manual sessions when desync tracing is enabled.
- **75–77**, same manual session. At ticks 60312, 62458 and 65900, each pair agreed on the eater, RNG and next Thing ID before the client recorded the raw humanlike meat tale. The host went directly to the food-poisoning roll. Desync 77 also captured a client-only tale ID allocation. The ingestion patch uses the pawn's own player faction for tale eligibility and recording. The original disagreement could also involve the food or pawn state, which new traces print alongside both faction IDs. The gameplay trigger is likely uncommon in most colonies and recurring with raw humanlike meat or corpses.
- The same session reported config differences for Map Preview window position and Dubs Performance Analyzer display defaults. Join comparison now ignores the reviewed local fields, preserves enabled or custom analyzer patches, and still compares gameplay settings. The session used matching game and mod files.
- The manual-session fixes passed 417 Multiplayer tests offline and are deployed to Quicktest. The Steam host still has alpha.3. Archive 78 belongs to the same session as the eating desyncs, so verification of the ingestion fix remains pending. Cumulative paired command coverage remains 646/653.

- **71** first differed at tick 23027. Only the client ran `GenStep_ElevationFertility` on Map Preview's worker during a map tick. Multiplayer now disables its preview and toolbar. World tile selection is a common gameplay trigger.
- **72 and 73** followed reconnects with no validated tick. At 23693 the peers already had different map RNG before job cleanup. At 24376 they started with equal map RNG but despawned through different paths during fixture cleanup. The game queried pause while the client had no restored map clock, interrupting a pawn's job initialization. Multiplayer now preserves the native pause result in that interval and suppresses Core SK's hopper alert while the client has no current map. Both recovery desyncs await paired confirmation. The exact cleanup paths are specific to Quicktest.
- **Desync 70**, last valid tick 11101. At session tick 11159 (map tick 3200), Simple Sidearms split a weapon stack for pawn 7116 on the client alone during its combat wait. The Sidearms config hashes match. In the pinned DLL, reading the memory component can rewrite saved weapon preferences based on the CE loadout, and weapon scoring uses inventory iteration order for ties. The patch makes interface reads skip reconciliation and orders carried candidates by shared ID after equipped weapons. Debug archives also record the primary weapon and carried stacks at selection. Which input first differed remains open. Gameplay exposure is plausible when a drafted pawn waits with multiple weapons. Quicktest recovered on its second rejoin attempt.
- **Desync 69**, last valid tick 7981. Both peers produced matching traces when the test festival was created at 8022. At 8037 only the client allocated a ritual session ID. The host never logged opening the dialog. Both opened it after rejoin. Quicktest now exchanges and checks the registered ideology, precept ID and seed from both peers before opening the festival. It also traces how the native sync worker decodes the actual command. The first cause is open. Normal gameplay risk appears low and is tied to opening an Ideology ritual, especially a newly created one.
- **Desync 68** first differed at tick 20525 when the host generated an extra gene-set label while grouping transporter cargo. Gene labels now use a seed derived from the ordered gene definitions and restore the outer RNG. The transporter scenario passed both phases of run `5164-15891-10461`. The gameplay trigger involves genepacks or xenogerms whose label caches were populated differently.
- **Desync 67**, last valid tick 8233. At 8272 only the client allocated a session ID when opening the festival dialog. Ritual and ritual-ability replay now creates shared sessions ahead of local window dispatch. In run `21541-18144-11974`, both peers logged identical festival session creation in both phases.
- **Desyncs 65 and 66**, last valid ticks 16627 and 41950. A test ship continued counting down after cancellation and entered `ShipCountdown.CountdownEnded` with different peer RNG states. The expiry now uses the shared world RNG, and Quicktest holds its test countdown until synchronized cancellation. The gameplay risk is limited to ship launches.
- **Desync 64**, last valid tick 13204. After a new settlement map generated, cleanup found the client one Thing ID ahead with matching RNG and call stacks. All 338 map and generation-step ID ranges matched in the latest paired run, and empty settlement passed in both phases. The allocation remains unidentified. New map generation is the trigger, with frequency uncertain.
- **Desync 62**, tick 12280. Both peers ended the same Combat Extended fixture reload as incomplete. Host then issued `LayDown` and client wandered. Core SK allocated one discarded medical job inside its refuel throttle before the real job selection. Multiplayer now limits that probe to the two intended refuel scanners. The audit flags `NonScanJob` calls used only as null checks. The exact sequence looks unlikely in ordinary play because it used command-only workers and supplies. The reason for the different bed result remains open.
- **Desyncs 60 and 61** first differed at ticks 10972 and 24893. The same CE stabilization fixture entered a new cell on one peer while the other proceeded to its health tick. Quicktest now clears the synthetic wound and its outstanding jobs before the live phase. The cause of the earlier movement difference remains open. The next archives record positions, destinations and remaining movement cost before cell entry.
- Both peers still log the reflection-only dependency warning during startup. Desync 58's earlier mood difference remains unattributed. [Optimizer review](lab/PERFORMANCE-OPTIMIZER.md)

## Evidence and history

Quicktest keeps both peer logs, the latest desync per role, and the paired reports and inventories used for cumulative coverage under `.lab/r/HSK-quicktest/`. Query the relevant token, scenario, mod, or method before reading a large report. The detailed prior work log remains in Git at `2d8977e:PROGRESS.md`. Package-level evidence is in [MOD-COMPATIBILITY.md](MOD-COMPATIBILITY.md).
