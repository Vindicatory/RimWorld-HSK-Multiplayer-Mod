# In-game command regression plan

The target is one repeatable two-peer regression per distinct gameplay action in the pinned HSK profile. Each regression should exercise the normal player entry point and check the resulting shared state on the host and client. The existing **Run all desync tests** action is the entry point for the growing suite.

The `Start-HSK-Host+Client.cmd --test-all` launcher runs the offline checks and audit, starts the prepared profile, and runs the full two-peer suite automatically. The full suite repeats after a Multiplayer join point and client reload. Add new gameplay scenarios to the default full suite so each launch exercises the entire current inventory of implemented checks.

Keep setup, actions, and assertions together in one scenario when they share state. Choice letters, ideology rituals, and pawn orders and treatment use synchronized cleanup after each scenario. Register a restore when a scenario changes a fixture that another scenario can use. The host sends the cleanup command, and both peers verify the result before continuing. A cleanup failure stops the affected group. Other groups keep running, and end-of-phase cleanup can retry the pending restores. The report marks successful boundaries with `isolation=restored`.

Use a separate fixture when two scenarios check different effects on the same kind of object. The containment cancellation and transfer destination scenarios use separate platform and pawn fixtures. When a live check intentionally needs an earlier command, declare the dependency in `HskQuicktestResumePlan`. Recovery rebuilds the full prerequisite chain, and a failed setup skips the checks that depend on it.

For related alternatives with per-scenario cleanup, register their names together in `HskQuicktestResumePlan.reuseFamilies`. Both peers reuse a group only when every member has a saved paired pass and still has a cleanup boundary. Keep live prerequisites outside these groups.

The static audit found 488 command-related rows across 44 of the 148 active packages. It found 154 rows with registration evidence and 334 rows requiring review. Several rows can describe the same action, and controls generated from definitions or runtime context can require discovery in the game. Use the inventory milestone to establish the number of distinct actions. The paired registries contain 53 native Combat Extended player registrations. Defensive Positions contributed six registrations to the initial inventory.

## Build the command inventory

Quicktest records each peer's actual Multiplayer registrations in `HSK-CommandInventory.log` when it connects. A marker in `Player.log` identifies the matching capture for the current session. The capture also records the first use of supported gizmos, toggles, float-menu options, designators, and mod dialogs. Dynamic Multiplayer actions record their actual callback and command ID. A replay entry records that the handler returned on that peer. Gameplay assertions belong to the regression cases.

To collect in another multiplayer debug session, use **Debug actions → HSK Multiplayer Lab → Start command inventory capture**. Exercise the controls on the host and client, then regenerate the report while the logs are available.

```cmd
lab\Audit-Rng.cmd .lab\r\HSK-quicktest
lab\Audit-Rng.cmd .lab\r\HSK-quicktest --catalog
lab\Audit-Rng.cmd .lab\r\HSK-quicktest --commands
```

The first two commands refresh the static evidence after a profile or build change. The third joins the existing evidence and logs into `command-inventory.tsv` and `command-inventory-packages.tsv` in the selected run directory. Static and runtime methods are joined by assembly module ID and metadata token, so overloads and same-name DLLs keep their own records. The inventory also displays signatures and each peer's wire IDs. A partial or missing registry remains pending. Packages with no evidence still appear in the package report.

The initial combined report covers all 181 packages. It contains 516 static entries across 51 packages, including 488 from active packages and 28 from optional packages. The first join with the capture build adds the two real runtime registries to this baseline.

Normal input coverage expands with the controls exercised in-game. A callback can dispatch through another method, and a dialog open is evidence of the entry point only. Follow unresolved entries through their caller, packet, and saved-state change. Also review XML-generated controls and context-specific actions that appear only with certain equipment, DLC content, maps, factions, or permissions. Optional and excluded packages get their own prepared profiles when their fixtures are ready.

## Implementation order

| Milestone | Deliverable | Completion check |
| --- | --- | --- |
| 1. Inventory | Export the runtime registry with stable signatures and declaring assemblies. Merge it with the static command audit and an in-game inventory of gizmos, float menus, hotkeys, dialogs, and designators. Record the package, entry point, expected command, fixture, and state assertion for each action. | Every candidate in the pinned profile has an inventory entry or a documented reason it can stay local. A new registration or an unresolved gameplay control appears as a coverage gap. |
| 2. Test runner and fixtures | Extend the one-click runner with resettable test saves, host and client action dispatch, and a command observation hook. Start with a map containing HSK salvage, CE turrets and ammo, and hauling targets. Add a second map when a scenario requires it. | Replaying a case from the same fixture reports the command signature and replay tick, expected effect, and comparable state on both peers. Missing fixtures and absent or duplicate commands have explicit results. |
| 3. Regressions for observed failures | Cover turret assignment, fire mode, forced attack, bursts and reloads, HSK wreck deconstruction and container opening, Pick Up And Haul ordered jobs, and drug-policy RNG. Follow with Defensive Positions, CE loadouts and attachments, and Stargates. | Commands issued from the client replay on the host. The affected entities and RNG or ID state match after execution. The high-risk cases also pass after save and reconnect. |
| 4. Remaining active mods | Reuse fixtures by system for storage, medicine, scheduling, construction, logistics, and cross-map travel. Parameterize similar actions and use representative and boundary inputs for each action. | Every gameplay action in the pinned inventory has a passing scenario or an open issue with a reproducible case. The one-click suite reports coverage against that inventory. |
| 5. Optional profile coverage | Prepare separate profiles for controls requiring optional or excluded packages and their supported combinations. Keep the inventory for any package whose prerequisite may be missing. | Each eligible action has a recorded fixture and result in its own profile. The main Quicktest inventory continues to represent the pinned active load order. |

### First fixture backlog

| Package or feature | Player entry point | Fixture | Expected effect on both peers |
| --- | --- | --- | --- |
| Combat Extended | Change fire mode or order a forced attack from a turret gizmo | Crewed CE turret, ammunition, and a target | The expected command replays once and the fire mode or forced target agrees. The subsequent shot agrees on ammo, remaining burst, and map RNG. |
| Core SK wreck | Order deconstruction or salvage | Landed HSK wreck that permits salvage | The same job starts, the wreck is removed, and the same loot appears with matching thing IDs. |
| Container loot | Open a container through the available command | Unopened container with deterministic loot that includes food | The container opens once and loot, ingredients, thing IDs, and RNG agree. |
| Pick Up And Haul | Give a pawn prioritized hauling work | Carrier with space for items and a valid destination | The job and reservations agree. Cover an inventory pickup and unload, followed by a separate check for the branch where unloading is unnecessary. |
| Performance Optimizer and Ideology | Evaluate drug policy from a gameplay job | Pawn with a chance-based drug precept and drug hauling available | Different local query histories yield the same decision and consume the same RNG. |
| Defensive Positions | Save, recall, and clear a formation | Draftable squad with several distinct cells | Slot and squad membership agree, including after reconnect. |
| Core SK Stargate | Stage and recall a transfer | Two charged gates with a staged occupant | Both peers agree on the pawn's location, charge spent, and pending transit across reconnect. |

### Implemented command scenarios

The full runner tests the building switches as a batch. It prepares one building per required class and runs each registered handler separately. The client changes the saved value and the host restores it. Each step checks the target, replay count, acting peer and value.

| Package | Registered player commands with scenarios | Remaining to implement |
| --- | --- | ---: |
| Rimatomics | 49 of 49, including fuel, upgrades, research, paid purchases and trade, launch orders, ammunition, reactor control fields and targeting | 0 |
| Dubs Bad Hygiene | 37 of 37, including room access, bed assignments, temperature, water and sewage, and irrigation. Three registrations are conditional on a building using the legacy assignment component. | 0 |
| Combat Extended | 53 of 53 native player registrations. Two autoloader scenarios require an active building definition. | 0 |
| Hospitality | 23 of 23 player registrations | 0 |
| Named HSK commands in the previous runtime inventory | 190 of 190 player commands have scenarios. The inventory also contains eight internal Snap Out registrations exercised through the calming job where applicable. | 0 |
| Work Tab and Extended Loadout registrations | Seven of seven commands have scenarios and paired passes. | 0 |

Quicktest now supplies hidden test buildings for the three legacy hygiene assignment registrations, the kick designation, and the Combat Extended autoloader. The definitions are part of the HSK profile overlay and require their respective mods. Actual passes and skips are in the paired run report.

### Current registry backlog

| Batch | Scenario work | Paired verification |
| --- | --- | --- |
| Combat Extended | Six registrations. Exercise turret reload, autoloader policy and reload controls, and mech ammo pickup plus single and batched magazine settings. | Pending |
| Dubs Bad Hygiene | Four registrations. Toggle the kick designation, assign and clear a bed, and cycle the legacy gender setting. | Pending |
| Snap Out | Eight registrations. Check the safety command, run both recovery job drivers, and observe reservation, toil creation, attempt, chance calculation, and message selection in the live calming job. | Pending |
| Shared filter API | Two registrations. Edit and restore both quality and hit point ranges on a dedicated stockpile. | Pending |
| Multiplayer backlog | All 71 registrations have scenarios. The earlier 26 cover colony settings, filters, and caravan planning. The final 45 are listed below. | See the latest paired coverage in [PROGRESS.md](PROGRESS.md). |

| Final Multiplayer batch | Registrations | Main checks |
| --- | ---: | --- |
| Trade and transport | 7 | Sell an item through orbital trade, cancel or reset a deal, toggle gift mode, and accept, reset, or remove a pod load. |
| Caravans | 6 | Start departure, reform, and create, reset, cancel or accept a split. |
| Quest, dialogs, styling, faction relations and world registration | 8 | Choose a quest branch, handle dialog versions, apply and restore appearance and faction relations, and register world objects and pawns. |
| DLC controls and casts | 7 | Planting cells, baby food policies, genepack queues, embryo bills, pregnancy preferences, self-cast orders and ritual ability orders. |
| Portal and ritual sessions | 9 | Create, reset, remove or accept portal loading and exercise ordinary and psychic ritual session callbacks. |
| World travel menus | 2 | Reconstruct the caravan and transport pod menu callbacks against a dedicated world object and verify their arguments. |
| Combat Extended controls | 5 | Apply and clear attachment configurations, set the fire arc and interception filter, and target and clear a world artillery order. |
| Faction creation | 1 | Create a secondary faction without a base and restore the issuing peer's faction. Requires a multifaction session. |

### Colony-management registrations

The full suite also includes 15 new scenarios for 45 registrations that lacked a paired pass in run `1803-4265-12690`. It uses dedicated fixtures, alternates the issuing peer, and checks the resulting state on each peer in the initial and rejoin phases.

| Scenario group | Registrations | Main checks |
| --- | ---: | --- |
| Pawn controls, schedule and inventory stock | 9 | Draft, change fire-at-will, edit name and title, set work priority, edit and copy a schedule, and change the stocked item and amount. |
| Drug, apparel, food and reading policies | 13 | Create, assign, restore and delete temporary policies, and rename a drug policy. |
| Areas, stockpiles and designations | 10 | Create, rename, invert, assign and delete an area, set or copy storage settings, delete the stockpile, and add and remove a haul designation. |
| Beds, bills, research, heating and gathering | 13 | Toggle medical use, assign a bed, paste and reorder bills, change bill storage, start and stop research, set and reset temperature, and toggle a gathering spot. |

Run `25807-30466-3176` verified 35 of these 45 registrations through matching peer assertions before and after rejoin. The remaining ten are tracked in [PROGRESS.md](PROGRESS.md).

### Synchronized settings

All 63 base-game and DLC settings in this batch have separate full-suite scenarios. Each scenario submits an edit through the native Multiplayer field watcher, verifies local rollback before replay, checks the exact target and value on each peer, and restores the starting value from the other peer. The initial and rejoin phases both exercise these cases.

| Group | Fields | Checks |
| --- | ---: | --- |
| Pawn settings | 11 | Medical care, self-tend, hostility response, follow toggles, slave interaction, prisoner conversion and execution flags, caravan carry, entropy limit and target psyfocus. |
| Quest and faction settings | 3 | Quest dismissal and the royal-favor and goodwill reward preferences. |
| Production bill settings | 18 | Pause, suspend, search radius, skill and product ranges, worker restrictions, repeat and target counts, pause thresholds and product inclusion flags. |
| Drug policy entries | 7 | Addiction and recreation permissions, scheduled use, inventory count, frequency, and mood and recreation thresholds. |
| Auto-slaughter | 6 | Total and age- and sex-specific limits, and the pregnancy exemption. |
| Ideology and pen automation | 4 | Dryad caste, desired connection strength, automatic cutting, and neural-supercharger use. |
| Biotech | 8 | Hemogen and gene-bank settings, mechanitor recharge thresholds, auto-repair, and carrier fill levels. |
| Anomaly | 6 | Study, containment mode, bioferrite extraction, and activity and suppression settings. |

The indexed cases check a second row for unintended changes. The DLC fixture buildings and pawns are retired before live tests. All 63 settings passed on both peers before and after rejoin in run `25807-30466-3176`. The latest overall comparison is in [PROGRESS.md](PROGRESS.md).

### Map actions

The next batch adds 16 full-suite scenarios for 22 registrations without a paired pass in run `25807-30466-3176`. Each scenario uses dedicated fixtures and checks the synchronized action and resulting state on both peers.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Building ownership | 8 | Assign and unassign a meditation spot, throne, deathrest casket and grave. Assert both the owner list and pawn ownership. |
| Animals | 9 | Change the master and training request, toggle both follow columns, add and remove a slaughter mark and sterilization bill, and show and hide a species in the pen display. |
| Matching zones | 2 | Create a stockpile from the trade beacon and a growing zone from the sun lamp. Compare the exact cells and delete the temporary zones. |
| Gear | 3 | Drop one inventory item, order ingestion of the selected meal, and clear an apparel force flag while the pawn keeps wearing the item. |

Fourteen registrations are verified in retained paired reports. Eight await a paired pass.

### Cargo and caravan actions

This batch adds 12 scenarios and extends the existing portal scenario. It addresses 17 registrations without a paired pass in run `25807-30466-3176`.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Containers and gene banks | 5 | Eject contents from a grave, crate, regular cryptosleep casket and ancient cryptosleep casket. Drop a genepack through the contents tab. Check the released object, its cell, and remaining contents. |
| Transport and portal loading | 5 | Open a pod loading session through its native command, reduce queued cargo, eject loaded cargo, and cancel a pod and portal load. |
| Caravan actions | 5 | Order a route, pause and resume, equip and stow an item, and merge two selected caravans. Check the destination, gear ownership and surviving caravan ID. |
| Quest and construction | 2 | Accept a fixture quest and cancel a reinstall blueprint while retaining the original building. |

All 17 passed in the retained paired reports.

### Caravan roster and settlement actions

Ten scenarios cover 11 additional Multiplayer registrations. Both peers must observe the registered command and agree on the resulting state.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Formation roster | 3 | Join an existing roster, remove the same pawn, and cancel formation while keeping both pawns on the map. |
| Caravan cargo | 4 | Abandon one item or a grouped cargo entry, each in full and by amount. The grouped partial case crosses a stack boundary and preserves unrelated cargo. |
| Caravan banishment | 1 | Banish a fixture pawn and verify their cargo stays with the other caravan member. |
| Settlement interactions | 3 | Open trade sessions with and without negotiator filters, open a gift session and fulfill a trade request. Check the session type, deducted goods and goodwill reward. |

Ten passed on both peers before and after rejoin in run `24246-8243-24909`. The trade request still needs a paired pass with the adjusted goodwill assertion.

### Settlement lifecycle

Three independent scenarios exercise three additional registrations. Each uses a temporary site away from the main colony and verifies its cleanup.

| Scenario | Checks |
| --- | --- |
| Settle an empty tile | Verify the native map generation, the original caravan member on the new home map, and their delivered cargo. |
| Settle an existing map | Convert a loaded encounter into a home settlement. Verify the original map and pawn stay in place, the encounter is removed, and the cargo is dropped. |
| Abandon a loaded settlement | Abandon an empty secondary home. Verify its map is removed, the abandoned settlement marker appears, and the primary home remains loaded. |

All three passed on both peers before and after rejoin in run `24246-8243-24909`. The [hostile settlement attack](#ship-commands-hostile-settlements-and-anomaly-selection) has a separate scenario.

### Royalty, monuments and targeted orders

Twelve scenarios exercise 15 additional registrations. Work orders are asserted while the map is paused and cleared before the live phase.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Royal titles and permits | 4 | Grant a permit, reject duplicates, refund it at the expected favor cost, reset its allocation and renounce a title. |
| Monument markers | 3 | Place matching and complete blueprint sets, then cancel a separate monument. Check the exact blueprint cells and the returned marker. |
| Anomaly interactions | 4 | Order a pawn to investigate the starting monolith, decipher a floor etching, analyze a sample and unjam a labyrinth door. |
| Item and ability targeting | 4 | Queue a psylink neuroformer use, Work Drive, Invisibility and an apparel jump. Check the acting pawn, verb and target. |

Thirteen passed on both peers before and after rejoin in run `24246-8243-24909`. Work Drive and Invisibility still need a paired pass.

### Choice letters and ritual roles

Fifteen scenarios cover 21 further player registrations. Letter tests exercise the native callbacks, inspect the quest signal or pawn state, and remove temporary letters, quests and pawns before the live phase. Ritual tests use Multiplayer sessions to replay role changes and verify the final assignment.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Quest rewards and join offers | 5 | Select a specific reward pawn and accept or reject joiner and visitor letters. Verify the distinct quest signals and their subjects where present. |
| Ransom decisions | 2 | Confirm release returns the captive to the map and rejection keeps the pawn with the captors. |
| Childhood and growth | 3 | Enslave or emancipate a child and check the selected passion and trait on the growth letter. |
| Creep joiners | 3 | Accept, reject or arrest the joiner. Check the emitted signals and whether the letter stays open. |
| Ordinary and psychic ritual roles | 8 | Assign a spectator or chanter, assign and replace a role, and remove a participant in each session type. |

Eleven passed on both peers before and after rejoin in run `24246-8243-24909`. Creep arrest and rejection plus the ritual role registrations still need a paired pass.

### Mechanitor controls, treatment and ritual interactions

Ten scenarios and two expanded ritual scenarios exercise 16 further player registrations. The checks use dedicated pawns, equipment and ritual sessions.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Mechanitor controls | 6 | Move a mech between groups through both menus, select a work mode, change the mech color, disconnect a mech and start band node tuning. |
| Gene assembler and treatment | 2 | Eject only the chosen genepack from its bank and verify that Death Refusal consumes a charge and starts resurrection. |
| Prisoner and slave menus | 2 | Set the target ideology for conversion and cancel an execution selection. |
| Ritual participation | 6 | Join or change roles via left and right clicks for both ritual interfaces, then check a chanter leaving and the invoker canceling an active psychic ritual. |

Ten passed on both peers before and after rejoin in run `24246-8243-24909`. The six ritual participation commands still need a paired pass. The resurrection scenario checks command acceptance and the timer while the map is paused.

### Royal permits, transport and construction styles

Fifteen scenarios exercise 21 further player registrations. Transport and ceremony scenarios use temporary fixtures and remove them before the live phase.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Royal permits | 7 | Request aid, laborers, a shuttle, a supply drop and an orbital strike. For caravan supplies and shuttle transfers, verify the destination or inventory and the favor charge. |
| Shuttle and transport pod controls | 6 | Enable shuttle autoload, dismiss or send a shuttle, set a destination, and use a launcher to place and launch a transport pod. Verify the load, arrival action or fuel use as applicable. |
| Ideology and construction styles | 4 | Add, replace and remove style categories, then apply a style to selected blueprints and check an unselected blueprint. |
| Bestowing ceremony | 4 | Open the ceremony from the gizmo and float menu, remove a guest during the ceremony, and verify the quest signal sent by the cancel confirmation. |

Fifteen passed on both peers before and after rejoin in run `24246-8243-24909`. Transport pod and bestowing commands still need a paired pass. The ceremony scenario also checks cleanup before anyone joins the ceremony.

### Targeted orders, festivals and ideology changes

Thirteen scenarios exercise 18 additional Multiplayer registrations.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Targeted orders and psycasts | 9 | Check monolith inspection, entity transfer, obelisk and corpse deactivation, melee orders, local and world psycasts, cast warmup, and rocketswarm aiming. Assert the selected target, queued job or stance before the live phase. |
| Festivals and ideology changes | 9 | Open a festival, start it with two pawns, remove a participant and cancel. Exercise the social and ritual role menus, then submit a reform draft and verify the changed ideology and consumed development points. |

All 18 await a pass on both peers before and after rejoin.

### Colony menus, shuttle loading and special abilities

Fourteen new scenarios and two expanded ritual role scenarios exercise 16 additional Multiplayer registrations.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Colony and animal menus | 6 | Change a bed's owner type, add the selected worktable recipe, release a trained animal, unforbid all eligible things, clear hunt designations, and confirm a planting spot beside a building. Restore the original settings or orders while the map is paused. |
| Shuttle loading | 2 | Order an undrafted colonist to collect a downed passenger and a drafted carrier to place a held passenger in the shuttle. Verify both job targets and the loading state, then cancel loading. |
| Special abilities and treatment | 6 | Toggle dryad healing and a mech turret, queue Longjump and the destination stage of Skip, open the anima linking session, and toggle automatic age reversal for the tuned pawn. |
| Ritual role menus | 2 | Use the automatic role selection on both standard and psychic ritual widgets and check that the selected pawn leaves the spectator group and receives a role. |

All 16 await paired verification before and after rejoin.

### Ship commands, hostile settlements and Anomaly selection

Six new scenarios cover six player registrations. The two gene extractor scenarios now prepare powered extractors and donors with an inheritable gene.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Ship controls | 2 | Start the reactor on an isolated ship and check the startup state and deadline. Start the launch countdown on a ready ship with a passenger, then cancel it before the ending. |
| Settlement attack | 1 | Enter a temporary hostile settlement from the active caravan. Check that the drafted pawn and cargo arrive on the encounter map and the caravan is removed. |
| Anomaly selection | 2 | Open the Golden Cube deactivation confirmation and the contained Nociosphere destination selector. Check that opening each control preserves the shared entity state and close the test UI. |
| Planting queue | 1 | Queue two distinct soil cells from opposite peers and replay the HSK clear command. Check that the queue is empty and the seed is still present. |

All six await a pass on both peers before and after rejoin. The Unnatural Corpse fixture also exercises copying a pawn whose optional Alien Race appearance lists are missing.

### Alternating host and client edits on independent targets

The full suite includes 43 additional scenarios using the same test pawns, worktables and policy data. Each scenario checks its target after replay and verifies the other target at each step. Host and client take turns applying and restoring the changes.

| Group | Scenarios | Checks |
| --- | ---: | --- |
| Production bills | 18 | Edit two bills on the same bench and check that the matching setting on a third bill at a different bench stays unchanged. |
| Drug and auto-slaughter policy entries | 13 | Edit two different drug entries or two unoccupied animal species without overwriting the other entry. |
| Pawn and psychic settings | 8 | Check medical care, self-tending, hostility response, animal following, caravan carrying and psycast preferences on two pawns. |
| Schedules and loadouts | 4 | Paste different timetables, edit hourly Work Tab work-type and work-giver priorities, and add or remove slots on two personal Combat Extended loadouts. |

These scenarios extend existing registration coverage with target and index isolation. All 43 await a matching pass in both phases.

### Pawn orders, targeted items and dialogue replay

| Scenarios added to `--test-all` | Count | Paired assertions |
| --- | ---: | --- |
| Pawn orders from the other peer | 11 | Arrest, capture, rescue, return a slave, carry to a casket, capture an entity, deliver a carried pawn or entity to four destinations, and drop a carried pawn. Check the exact job or drop result. |
| Targeted item orders | 6 | Order the resurrector from both peers against two corpses and reject a living target. Check the caster's item and destination and check the other pawn's job queue. |
| Dialogue replay | 5 | Select both branches, switch between host and client, reject older or future versions, and reject a duplicate click after the branch changes. |

An enclosed prison cell and a synchronized carry setup repair seven previously skipped pawn-order scenarios. Persistent dialogues use the saved dialogue object, so another window on screen no longer blocks their scenario. The unversioned dialogue still requires a clear native window slot.

Targeted items now send the pawn selected by the UI with the item and target. The new handler replaces the previous `CompTargetable.OrderForceTarget` registration. Offline tests cover replay with a pending local targeting selection and restoration after a replay exception. The last recorded registry had 549 of 652 registrations paired-verified, with 103 pending. These additions await the first paired run with the revised registry.

### Quarry assignment and static cast orders

| Registrations | Scenarios | Paired assertions |
| --- | ---: | --- |
| `CompAssignableToPawn.TryAssignPawn` and `TryUnassignPawn` | 1 | The client assigns a colonist to a mini quarry and the host clears the same assignment. Both peers check the membership of the colonist in the assignment list. |
| `Verb_CastBase.OrderForceTarget` | 9 | Order shots from four variants of psychic shock and insanity lances, the biomutation lance, three orbital targeters, and the tornado generator. Check the caster's job, exact verb, and pawn or cell target before clearing the test order. |

All three identified registrations have scenarios in `--test-all` and await their first paired pass. The two vanilla launcher registrations are candidates for a separate profile without Combat Extended. Equivalent Combat Extended commands already have scenarios in the standard profile.

### DLC device actions

Fourteen scenarios cover 20 registrations without a paired pass in run `25807-30466-3176`. They use dedicated fixtures for queued work, occupied devices and equipment toggles. The cases check the replay target and the resulting state on both peers, including returned occupants and dropped resources. Quicktest removes the fixtures before the live phase.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Gene assembly and extraction | 4 | Start and reset an assembly order with a linked genepack. Cancel pending entry and active extraction on separate extractors. |
| Growth vats | 3 | Select an embryo, cancel loading, and end growth to return the test pawn to the map. |
| Subcore scanner | 2 | Initialize the scanner and eject the seeded ingredient. |
| Storage and automation | 5 | Toggle genepack loading, eject the bank contents, toggle mech auto-repair, and toggle and unload the wastepack atomizer. |
| Pawn care | 4 | Toggle automatic waking, wake a deathresting pawn, create a surgery bill, and allow guest use of the neural supercharger. |
| Anomaly harvesting | 2 | Toggle unloading and eject bioferrite while preserving the fractional balance. |

Run `9216-26792-4204` passed 19 of the 20 registrations in both phases.

### Facility actions

Thirteen scenarios exercise 15 registrations without a paired pass in run `25807-30466-3176`.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Building controls | 5 | Toggle hold-open, trap rearming, popper rebuilding and automatic refuelling. Request and cancel a power flick. |
| Growing zones and pens | 4 | Change sowing and cutting permissions independently and rename a growing zone and pen marker. |
| Storage groups | 4 | Link two selected shelves and unlink one to dissolve the group. Create a separate group through the naming dialog and rename it in place. |
| Workshop and Anomaly | 2 | Cancel an unfinished item and verify the quantity and identity of recovered cloth. Create a corpse stockpile and verify its cells and filter. |

Run `9216-26792-4204` passed 14 of the 15 registrations in both phases.

### Pawn orders, treatment and containment

Twenty-four scenarios exercise 27 registrations without a paired pass in run `25807-30466-3176`. Menu cases clear prior fixture orders, select the acting pawn, and replay the enabled callback with the selected map cell. They check the ordered job and its targets before the map resumes. Confirmation cases click the native dialog action and verify the resulting order, bill or selected patient on both peers.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Pawn orders | 14 | Issue movement, arrest, rescue, capture, medical rest and apparel reload orders. Check drafted carrying to beds, cryptosleep caskets and a holding platform, plus dropping a carried pawn. |
| Prisoner interactions | 2 | Change and restore the primary interaction and a secondary interaction independently. |
| Biotech | 8 | Order and cancel three treatments. Verify both gene extractor entry paths, including the confirmation callback for a donor with a replicating xenogerm. |
| Anomaly | 3 | Cancel a capture request and a transfer, and toggle study on a fixture sample. Temporary fixtures use their own study properties so these paths can run before monolith activation. |

Run `9216-26792-4204` passed 16 of the 27 registrations in both phases. The embryo cancellation scenario now reports the bill, target and spawn state individually.

### Colony utility and equipment controls

Twenty scenarios exercise 21 registrations. Grouped controls use a third fixture to verify that the operation only changes the selected equipment. Plant cases restore any new designations from the test. Combat equipment cases check queued state or ejected contents on the paused map.

| Group | Registrations | Checks |
| --- | ---: | --- |
| Utilities | 4 | Reconnect a device between separate power nets, reset an atmospheric heater, and change the selected buildings' fuel targets and scan mineral. |
| Lighting | 3 | Set and restore a light color, paste one color across the selection, and toggle darklight between normal and dark in a group. |
| Growing and work | 5 | Choose a crop through either the base game or Dubs Mint Menus, mark plants blocking a turbine, cut blighted crops while leaving healthy ones alone, and clear prioritized work. |
| Pawn care and mechs | 4 | Change one infant feeder preference, toggle pod nutrition loading, interrupt the active biosculpter cycle, and verify carrier spawns against resource use and cooldown. |
| Stock combat controls | 5 | Start a fuse, set and clear a stock turret target, toggle hold fire, and eject a loaded stock mortar shell. The stock turret and mortar cases require native building definitions in the active profile. |

Run `9216-26792-4204` passed 14 of the 20 then-registered controls in both phases. The Mint Menu path was added after the run.

Purchases check the change in tradeable silver. Reactor filling checks the fuel definition in each slot. A single-field replay hook observes the reactor slider on the receiving peer, and the suite checks the resulting rod setting. The launch scenario verifies the destination, phase and countdown and removes its test pad before resuming ticks.

Temperature cases cross a configured limit and check the clamped value before resetting. Paired flow and power controls change the current value and restore it from the opposite peer. The transformer test expects the normal 10,000-unit step with Shift released. Local target and railgun cases check the target coordinates and clear the order while the fixture map is paused. A case with an unavailable target, or a one-way operation that would leave the fixture unchanged, reports a skip.

Each peer writes `HSK-CommandCoverage-<token>-<phase>.tsv` in its save-data directory. The launcher prints the intersection of matching assertions from both peers and both phases in the full test report. Unverified entries include commands requiring a fixture, commands observed only in manual play, and actions outside the registered-method replay hook. Designators retain their own scenario results.

| Scenario | Player control | Assertions |
| --- | --- | --- |
| CE fire, aim, and targeting area | The turret's three mode gizmos | Each accepted command replays once on the correct comp and advances to the expected mode. A full cycle restores the starting value. |
| CE hold fire | The turret's hold-fire toggle | An idle turret toggles to the opposite state and back. |
| HSK wreck designation | The Deconstruct and Cancel designators | An unmarked wreck acquires the deconstruction designation, then the second peer cancels it while the map is paused. |
| Forbid item | The stock forbid toggle on a map item | The synchronized `CompForbiddable` setter applies once per action. The second peer restores the original flag. |
| Pick Up And Haul | The mod's work scanner and the game's prioritized order entry | The second player's command replays once for the fixture pawn. The forced job reserves the item and storage cell, then the pawn carries the same item in inventory and unloads it into the stockpile. The logs compare replay tick, job and thing IDs, and RNG. |
| Pick Up And Haul empty inventory | The mod's unload decision | The check consumes no job ID when the fixture pawn has nothing to unload. |
| CE live turret | Manning order, forced attack, and reload control | The assigned pawn mans the KPV, a forced target replays, the turret spends ammunition, and a synchronized reload increases the magazine count. |
| CE handheld rifle | Fire and aim gizmos on the equipped M16 | Alternating peers cycle every available value and return to the starting mode. |
| CE ammunition | KPV ammo context menu, rifle unload menu and reload gizmo | Each KPV selection preserves its loaded ammunition and count. Unloading the M16 transfers its cartridges into the pawn's inventory. The reload command starts the expected forced job, then the live check requires a full magazine. |
| CE melee equipment and targeting | Equip and stow the knife through inventory callbacks, cycle hit height, choose and clear a body part, issue a melee attack | The peers check equipment identity and ownership, targeting state, the ordered target, then the loss of hit points on a nearby practice wall. |
| CE loadout editing | Import a temporary loadout, rename, add specific slots, edit counts and policy, reorder and remove slots, change the parent, assign and delete | Slot contents and order, parent ID and pawn assignment are checked after replay. Deletion must return the pawn to the default loadout. |
| CE loadout creation and copy | Open the loadout manager and exercise the create, add generic slot, copy and delete callbacks | Check basic defaults, generic count and policy, independent copied slots, distinct IDs and cleanup from alternate peers. |
| CE inventory and pickup | Inventory tab order callbacks, ground pickup counts, hold-record actions, and loadout commands | Check the selected pawn's item ownership and positions, order target and quantity, held records, and generated or updated loadout. |
| CE logistics and medical orders | Worn apparel reload, hand off ammunition, and issue stabilization orders with automatic and explicit medicine selection | Check the correct wearer, recipient, patient and medicine or ammunition targets, plus the ordered quantity where applicable. |
| CE forced-target cancel | Set a turret target and use its stop-attack gizmo from the other peer | Check the selected target cell and that cancellation clears it. |
| CE special weapon and armor orders | Order a charged apparel weapon to target an open cell, reload worn armor, and order natural armor repair | Check the verb and target cell, reload ammunition and worn item, or the target and ingredient IDs. |
| CE mech magazines | Order ammo pickup and change the target magazine counts on one or two mechs | Verify the pickup target and count, the single edit's scope, and propagation of the batch edit to both selected mechs. |
| Hospitality settings and guests | Change per-guest and map settings, apply shared defaults, recruit a guest, and send a visiting group home | Check the changed references and flags, propagation to the fixture group, faction and lord membership, and dismissal of the remaining guests. |
| Hospitality beds and vending | Set guest fees and vending prices, convert a bed both ways, and toggle vending | Check clamping and restoration, the replacement bed definition and construction properties, and the vending state. |
| Locks and Armor Racks | Change door settings, assign or copy owners, and move a pawn's armor rack assignment | Check the lock designation and owner lists and require exclusive rack ownership after transfer. |
| Rename Everything and RimFridge | Rename items and a fridge, recolour single items and a group, remove names, and toggle stack merging | Compare name, colour and merge state for the addressed objects, including controls that reconstruct their target after serialization. |
| Packable Containers and Tech Advancing | Change packing through the synchronized field and toggle, then edit a saved Tech Advancing setting | Compare the packing flag and the full settings vector, including restoration from the other peer. |
| Defensive Positions advanced controls | Toggle the advanced layout and set the last used slot | Compare both saved values and restore them from alternate peers. |
| Snap Out job | Give a calming order through the mod's work giver. Run safety and recovery jobs on separate fixture pawns. | Check the target, reservation, helper outputs, and live interaction. Record internal registrations only when the corresponding gameplay path is observed. |
| Set Up Camp | Activate the camp gizmo on a disposable caravan | Require a new camp map and successful arrival of the fixture pawn, then return to the home map. |
| CE autoloader | Toggle replacement policy and ask the loader to reload a neighboring turret | Compare the persistent policy and reload target. The pinned Quicktest profile has no active autoloader definition. |
| CE bipod | Deploy and close from the drafted weapon's gizmos | Require matching manual deploy requests and cleared close state. The case checks the order while paused. |
| CE underbarrel | Switch the equipped weapon to its alternate barrel and back, with separate and shared magazine fixtures | Check ammo and verb configuration, loaded and selected ammunition, and round count after each replay. |
| CE attachments | Apply and remove a weapon attachment through the editor and update the attachment list on a loadout slot | The weapon target configuration and the slot list must change and clear. The weapon case records a skip when the loaded definitions supply no compatible platform. |
| Extended Loadout personal slots | Alternate peers adding a specific item to one pawn and a generic item to another, changing a count and removing both slots | After each replay both pawns' personal lists and combined equipment requirements must agree with the expected definitions and counts. |
| Extended Loadout item picker | Add a rifle, compatible ammunition, and a generic item through the replacement picker handlers | Compare the personal slots and combined equipment requirements after each replay and removal. |
| Work Tab priority editing | Toggle manual priorities and change whole-day, hourly, and selected-hour priorities for work types and individual tasks | Check the affected hour, the neighboring hour, and restored manual-priority mode on both peers. |
| Extended Loadout assignment columns | Create a temporary global loadout, assign it to the last column, restore the original assignment and delete the temporary loadout | Every column of both fixture pawns is checked, including the adjacent columns and the other pawn's assignments. |
| ArchitectSense sleeping spots | The client places a human sleeping spot facing east and an animal sleeping spot facing north through their actual category items. The host cancels each blueprint. | Each case checks a single replay by the expected player on the expected cell, blueprint definition, rotation and material, reports the blueprint ID on both peers, then checks that cancellation clears the cell. |
| CE turret settings | Change and restore the CIWS ignored-target list and fire-arc enabled state through their synchronized settings callbacks | Both peers check the target list or the arc configuration after each command. The runner reports an unavailable fixture capability as a skip. |
| Defensive Positions formation | Two pawns' position menu and basic recall action | Each peer saves a distinct cell, orders a recall, and clears the other player's position. Every step checks the replay target and the saved cells or ordered destination. |
| Defensive Positions squad | Assign, replace and clear through the methods used by the squad hotkey | Both peers check ordered membership by thing ID and confirm the test slot disappears after clearing. The test uses an empty slot. |
| Core SK Stargate | Stage and dial on one gate, recall on another after reconnect | The same passenger ID must survive in transit with the sending faction. Both peers check gate charges, staging, arrivals and empty transit after recall. The fixture uses two gates on one map. |
| Container and salvage loot | Crate opening, deconstruction designation, and forced salvage order | The crate releases the prepared meal. Deconstruction releases a separate food drop. Both peers compare food IDs, counts, ingredients, and RNG. |

Use **Place command test fixtures** on a disposable map to prepare the KPV and wreck. Save the prepared map as a checkpoint for repeat runs. The command suite reports each step under the existing smoke run ID. An absent, duplicate, wrong-player, wrong-target, or wrong-state replay fails the scenario.

Use **Place hauling test fixture** on a paused map with six clear cells. Save before the run and reload before repeating. Repeat the inventory haul after a client reconnect to confirm the network path from a restored checkpoint.

The full launcher places the crate, wreck, stocked KPV, and hauling fixtures itself. The full run also places a pair of formation pawns and two charged Stargates. The Stargate case spans the initial and rejoin phases. The next milestone step is a full two-peer run and review of the paired coverage files. CE autoloader controls need a profile with an active autoloader definition and a compatible turret. The formation backlog includes verifying a saved Defensive Positions squad across a checkpoint. Use the command inventory to track each candidate through fixture setup, command execution, and a confirmed two-peer result.

## Case contract

1. Load a known save and select the acting peer, map, target, and initial game state. Use an isolated copy for commands that destroy or move entities.
2. Trigger the normal control and observe the resulting network command. For local presentation actions, verify that shared state stays the same.
3. Assert the expected gameplay effect on each peer. Check command count and replay order, target identity, affected state, RNG, and shared ID counters where relevant.
4. Repeat with the other peer for ownership-sensitive commands. For serialization-sensitive cases, repeat after reconnect. Use different local selection or camera state for paths tied to UI history.
5. Log package, action, acting peer, command signature, tick, and per-peer results under one run ID. A skip leaves a coverage gap and identifies the missing fixture.

Budget roughly one to two weeks for the inventory, runner, and first high-risk fixtures once the test saves are available. Treat the remaining pinned-profile coverage as several more weeks to a few months, depending on the inventory and the number of confirmed sync bugs. Track coverage by tested actions as the HSK snapshot changes.
