# HSK multiplayer mod compatibility

This inventory covers the pinned HSK snapshot at `5012010` and the lab's Quicktest profile for RimWorld `1.5.4409`. It includes all packages shipped in the snapshot, the official game and expansions in the profile, and the lab's Multiplayer build.

**181 packages** · **148 enabled in Quicktest** · **1 excluded from Quicktest** · **32 optional HSK packages**

Status snapshot dated 2026-12-05. [Packages with evidence](#packages-with-compatibility-evidence) · [Other Quicktest packages](#other-quicktest-packages) · [Optional HSK packages](#optional-packages-shipped-with-hsk)

| Status | Evidence needed |
| --- | --- |
| 🔴 Unstable | A known incompatibility remains open or the profile excludes the package for a simulation risk. |
| 🟠 Fix awaiting retest | The lab has a fix for a specific path. Repeat that scenario on both peers to verify it. |
| 🟡 Partially verified | A specific two-peer scenario passed. Other gameplay paths still need exercising. |
| 🟢 Stable | The relevant feature scenarios passed in repeated two-peer sessions on this profile, including save and reconnect where applicable. |
| ⚪ Unknown | The package has no recorded feature-level verification in this lab. |

Record the tested profile, action, and result in [PROGRESS.md](PROGRESS.md) when changing a status. A successful load or a static audit helps triage candidates. The stable label requires repeatable gameplay evidence.

## Packages with compatibility evidence

| Package | Package ID | Status | Quicktest | Evidence |
| --- | --- | --- | --- | --- |
| RocketMan - Performance Mod | `krkr.rocketman` | 🔴 Unstable | Excluded | Soyuz bases pawn tick frequency on the local camera. Cosmodrome also caches mutable stats and reachability. The catalog audit includes its plugin DLLs. [Profile notes](README.md#diagnose-and-verify-a-run) |
| Core SK | `skyarkhangel.hsk` | 🟠 Fix awaiting retest | Enabled | Stargate uses synced commands and save-backed transit. Fishing, earthquakes, strikes, and storm waves use shared RNG and preserve progress after reload. [RNG review](PROGRESS.md#gameplay-rng-and-reconnect-audit) |
| Common Sense | `avilmask.commonsense` | 🟠 Fix awaiting retest | Enabled | Wander jobs use shared RNG for their delay. Verify pawn wandering on both peers after reconnect. [RNG review](PROGRESS.md#gameplay-rng-and-reconnect-audit) |
| Defensive Positions | `unlimitedhugs.defensivepositions` | 🟠 Fix awaiting retest | Enabled | The lab replaces the legacy API version gate and registers the position and squad commands. Test saving, recalling, and clearing positions from both peers. [Findings](PROGRESS.md#stargate-and-defensive-positions) |
| AssortedTweaks | `thelonetec.assortedtweaks` | 🟠 Fix awaiting retest | Enabled | The multiplayer guard for the spawn-time ingredient rewrite covers Desync-18. Repeat the food-loot scenario. [Findings](PROGRESS.md#latest-desync-evidence) |
| Misc. Robots | `haplo.miscellaneous.robots` | 🟠 Fix awaiting retest | Enabled | Battery and missing-robot visual effects now use isolated RNG. Verify the robot lifecycle in co-op. [Audit notes](README.md#audit-random-calls-in-mod-dlls) |
| Pick Up And Haul | `mehni.pickupandhaul` | 🟠 Fix awaiting retest | Enabled | The unload job now gets an ID only when needed. Quicktest checks a client order, reservations, and delivery through pawn inventory. [Hauling fixture](README.md#in-game-desync-smoke-suite) |
| While You're Up (with add-on for PUAH) | `codeoptimist.jobsofopportunity` | 🟠 Fix awaiting retest | Hooks disabled with Multiplayer | Its opportunistic hauling changes job selection using render frames and transient caches. Ordinary Pick Up And Haul remains available. [Desync 59](PROGRESS.md#latest-desync-and-open-evidence) |
| Work Tab | `fluffy.worktab` | 🟠 Fix awaiting retest | Enabled | Work type and individual task priorities replay on both peers. The local preset menu is disabled during co-op. [Test plan](COMMAND-TEST-PLAN.md) |
| Combat Extended - Extended Loadout | `pirateby.ce.extendedloadout` | 🟠 Fix awaiting retest | Enabled | The replacement picker synchronizes specific and generic additions and refreshes combined requirements. [Test plan](COMMAND-TEST-PLAN.md) |
| Performance Optimizer | `taranchuk.performanceoptimizer` | 🟠 Fix awaiting retest | Enabled | Multiplayer bypasses the forbidden-state and drug-policy caches. The in-game suite checks the latter with repeatable RNG probes. The door reachability cache remains an audit candidate. [Findings](PROGRESS.md#drug-policy-cache-and-in-game-regression-coverage) |
| Simple FX: Smoke | `owlchemist.simplefx.smoke2` | 🟠 Fix awaiting retest | Enabled | Smoke fleck creation uses presentation RNG in multiplayer. Repeat with different camera or map views. [Findings](PROGRESS.md#full-colony-test-and-short-reloads) |
| Skynet | `skyarkhangel.skynet` | 🟠 Fix awaiting retest | Enabled | Corpse ticks and reanimation use their owning or incident map. Repeat the resurrection scenario with different views. [Findings](PROGRESS.md#full-colony-test-and-short-reloads) |
| RimThemesLite | `skyarkhangel.rimthemeslite` | 🟠 Fix awaiting retest | Enabled | The lab patched menu order and filtered appearance settings from the join comparison. Verify a fresh join. [Findings](PROGRESS.md#latest-desync-evidence) |
| Combat Extended | `ceteam.combatextended` | 🟡 Partially verified | Enabled | Both peers registered 51 commands and five serializers. Switching fire mode worked in a manual run. The latest fixes cover shared artillery spread and smoke diffusion after reconnect. [RNG review](PROGRESS.md#gameplay-rng-and-reconnect-audit) |
| Multiplayer | `rwmt.multiplayer` | 🟡 Partially verified | Enabled | Two-peer join and play worked in earlier runs. Registry and tick-boundary regressions pass. The new handshake still needs an in-game run. [Network review](PROGRESS.md#multiplayer-network-model-review) |

## Other Quicktest packages

| Package | Package ID | Status |
| --- | --- | --- |
| [1.5][KV] Save Storage, Outfit, Crafting, Drug, & Operation Settings | `savestoragesettings.kv.rw.fishtmp` | ⚪ Unknown |
| [777] Favourites! | `xeonovadan.rimworldfavourites` | ⚪ Unknown |
| [KV] More Trait Slots [1.4] | `moretraitslots.kv.rw` | ⚪ Unknown |
| [NL] Custom Portraits | `nals.customportraits` | ⚪ Unknown |
| [NL] Dynamic Portraits | `nals.dynamicportraits` | ⚪ Unknown |
| [XND] Rename Everything! (Continued) | `mlie.xndrenameeverything` | ⚪ Unknown |
| Allow Tool | `unlimitedhugs.allowtool` | ⚪ Unknown |
| Androids | `chjees.androids` | ⚪ Unknown |
| Animal Controls | `avilmask.animalcontrols` | ⚪ Unknown |
| Animal Tab | `fluffy.animaltab` | ⚪ Unknown |
| Animals are fun | `revolus.animalsarefun` | ⚪ Unknown |
| Animals Logic | `oblitus.animalslogic` | ⚪ Unknown |
| Architect Icons | `com.bymarcin.architecticons` | ⚪ Unknown |
| Area Unlocker | `fluffy.areaunlocker` | ⚪ Unknown |
| Armor Racks | `khamenman.armorracks` | ⚪ Unknown |
| AsariRace | `skyarkhangel.asarirace` | ⚪ Unknown |
| Ask Before Enter | `mlie.askbeforeenter` | ⚪ Unknown |
| Auto links | `automatic.autolinks` | ⚪ Unknown |
| Backup Power (Updated) | `mersid.backuppowerupdated` | ⚪ Unknown |
| Better Workbench Management | `falconne.bwm` | ⚪ Unknown |
| Blueprint Totals Tooltip | `chippedchap.blueprinttotalstooltip` | ⚪ Unknown |
| Camera+ | `brrainz.cameraplus` | ⚪ Unknown |
| Categorized Crafting Bills | `captainmuscles.categorizedbills` | ⚪ Unknown |
| Character Editor | `void.charactereditor` | ⚪ Unknown |
| Choose Your Medicine | `kopp.chooseyourmedicine` | ⚪ Unknown |
| Cleanie | `xandrmoro.rim.cleanie` | ⚪ Unknown |
| CM Color Coded Mood Bar [1.1+] | `crashm.colorcodedmoodbar.11` | ⚪ Unknown |
| Combat Extended Aimbot | `bustedbunny.combatextendedaimbot` | ⚪ Unknown |
| Coordinate Readout | `noquiem.coordread` | ⚪ Unknown |
| Core SK - Deep Storage | `lwm.deepstorage` | ⚪ Unknown |
| Core SK - Expanded Roofing | `wit.expandedroofing` | ⚪ Unknown |
| Core SK - Fertile Fields | `jamaicancastle.rf.fertilefields` | ⚪ Unknown |
| Core SK - MendAndRecycle | `notfood.mendandrecycle` | ⚪ Unknown |
| Core SK - RimFridge | `rimfridge.kv.rw` | ⚪ Unknown |
| CoreTranslation | `skyarkhangel.coretranslation` | ⚪ Unknown |
| CoreTranslation Anomaly DLC | `skyarkhangel.anomalytranslation` | ⚪ Unknown |
| CoreTranslation Biotech DLC | `skyarkhangel.biotechtranslation` | ⚪ Unknown |
| CoreTranslation Ideology DLC | `skyarkhangel.ideologytranslation` | ⚪ Unknown |
| CoreTranslation Royalty DLC | `skyarkhangel.royaltytranslation` | ⚪ Unknown |
| Ctrl F | `uuugggg.ctrlf` | ⚪ Unknown |
| Damage Indicators [1.5] | `caesarv6.damageindicators` | ⚪ Unknown |
| Darkest night SK | `skyarkhangel.darkestnight` | ⚪ Unknown |
| Designator Shapes | `merthsoft.designatorshapes` | ⚪ Unknown |
| Door Clearance | `owlchemist.doorclearance` | ⚪ Unknown |
| DragSelect | `telardo.dragselect` | ⚪ Unknown |
| Dubs Bad Hygiene | `dubwise.dubsbadhygiene` | ⚪ Unknown |
| Dubs Mint Menus | `dubwise.dubsmintmenus` | ⚪ Unknown |
| Dubs Mint Minimap | `dubwise.dubsmintminimap` | ⚪ Unknown |
| Dubs Performance Analyzer | `dubwise.dubsperformanceanalyzer.steam` | ⚪ Unknown |
| Dynamic Trade Interface | `zeracronius.dynamictradeinterface` | ⚪ Unknown |
| Energy Tab | `glucocorticoid.energytab` | ⚪ Unknown |
| Faction Interface | `dimonsever000.factioninterface.specific` | ⚪ Unknown |
| Fishery - Modding Library | `bs.fishery` | ⚪ Unknown |
| Flora reskin [Reupload] | `nimebeer.florareskin` | ⚪ Unknown |
| Follow Me | `fluffy.followme` | ⚪ Unknown |
| Geological Landforms | `m00nl1ght.geologicallandforms` | ⚪ Unknown |
| Glitterpedia | `dimonsever000.wiki.specific` | ⚪ Unknown |
| Graphics Settings+ | `telefonmast.graphicssettings` | ⚪ Unknown |
| Grouped Pawns Lists | `name.krypt.rimworld.pawntablegrouped` | ⚪ Unknown |
| Harmony | `brrainz.harmony` | ⚪ Unknown |
| Haul Explicitly | `likeafox.haulexplicitly` | ⚪ Unknown |
| HMC craftable all armors | `skyarkhangel.caa` | ⚪ Unknown |
| HMC mechanoids retexture | `hmc.w.a.mr` | ⚪ Unknown |
| HMC Mosquito remover | `arpomo6.hldcrm` | ⚪ Unknown |
| HMC realistic terraforming | `skyarkhangel.realisticterraform` | ⚪ Unknown |
| HMC Skharr's Weapon Replacer | `skharrs.replacer` | ⚪ Unknown |
| Hospitality | `orion.hospitality` | ⚪ Unknown |
| HSK Autosort and Mod Assistant | `dimonsever000.modindicator.specific` | ⚪ Unknown |
| HSK More Info | `glucocorticoid.hskmoreinfo` | ⚪ Unknown |
| HugsLib | `unlimitedhugs.hugslib` | ⚪ Unknown |
| Humanoid Alien Races | `erdelf.humanoidalienraces` | ⚪ Unknown |
| Killfeed | `kahdeg.killfeed` | ⚪ Unknown |
| Locks | `avius.locks` | ⚪ Unknown |
| Map Preview | `m00nl1ght.mappreview` | ⚪ Unknown |
| Minerals | `zacharyfoster.minerals` | ⚪ Unknown |
| Misc. Training (no Task) | `haplo.miscellaneous.trainingnotask` | ⚪ Unknown |
| Mod Medicine Patch | `antaioz.modmedicinepatch` | ⚪ Unknown |
| ModDiff | `name.krypt.rimworld.moddiff` | ⚪ Unknown |
| ModMetaData | `ludeon.rimworld` | ⚪ Unknown |
| ModMetaData | `ludeon.rimworld.anomaly` | ⚪ Unknown |
| ModMetaData | `ludeon.rimworld.biotech` | ⚪ Unknown |
| ModMetaData | `ludeon.rimworld.ideology` | ⚪ Unknown |
| ModMetaData | `ludeon.rimworld.royalty` | ⚪ Unknown |
| Moonlight | `owlchemist.moonlight` | ⚪ Unknown |
| MultiLang Colorful Traits | `multilangcolorfultraits.pirateby` | ⚪ Unknown |
| My Little Planet | `oblitus.mylittleplanet` | ⚪ Unknown |
| Need Bar Overflow | `amch.needbaroverflow` | ⚪ Unknown |
| NewRatkinPlus | `solaris.ratkinracemod` | ⚪ Unknown |
| No Job Authors | `doug.nojobauthors` | ⚪ Unknown |
| Non uno Pinata (don't drop items) | `avilmask.nonunopinata` | ⚪ Unknown |
| Numbers | `mehni.numbers` | ⚪ Unknown |
| Packable Containers | `andromeda.packablecontainers` | ⚪ Unknown |
| PatchOperationHighlander | `ccl.patchoperation.highlander` | ⚪ Unknown |
| Pawn Badge Fan Fork [Adopted] | `saucypigeon.pawnbadge` | ⚪ Unknown |
| Pawn quick info | `andromeda.pawnquickinfo` | ⚪ Unknown |
| Performance Fish | `bs.performance` | ⚪ Unknown |
| Planning Extended | `scherub.planningextended` | ⚪ Unknown |
| Prepare Landing for 1.5 | `m00nl1ght.unofficialupdates.preparelanding` | ⚪ Unknown |
| Prepatcher | `zetrith.prepatcher` | ⚪ Unknown |
| Quarry | `ogliss.thewhitecrayon.quarry` | ⚪ Unknown |
| Research Tree SK | `qwerty19106.researchtreesk` | ⚪ Unknown |
| Resize Architect Info | `nonnonstop.resizearchitectinfo` | ⚪ Unknown |
| Resize Character Info | `nonnonstop.resizecharacterinfo` | ⚪ Unknown |
| Resize Filter Tab | `nonnonstop.resizefiltertab` | ⚪ Unknown |
| Rimatomics | `dubwise.rimatomics` | ⚪ Unknown |
| Rimefeller | `dubwise.rimefeller` | ⚪ Unknown |
| Roo's Painting Expansion | `rooboid.paintings.ex` | ⚪ Unknown |
| RPG Style Inventory Revamped | `sandy.rpgstyleinventory.avilmask.revamped` | ⚪ Unknown |
| RT_Fuse_SK | `ratys.rtfuse` | ⚪ Unknown |
| RT_SolarFlareShield_SK | `ratys.rtsolarflareshield` | ⚪ Unknown |
| RWLayout | `name.krypt.rimworld.rwlayout.alpha2` | ⚪ Unknown |
| Scattered Flames | `owlchemist.scatteredflames` | ⚪ Unknown |
| SeedsPlease | `notfood.seedsplease` | ⚪ Unknown |
| Sensible Bed Ownership | `sensiblebedownership.1trickpwnyta` | ⚪ Unknown |
| Set Up Camp | `syrchalis.setupcamp` | ⚪ Unknown |
| Simple sidearms | `petetimessix.simplesidearms` | ⚪ Unknown |
| Snap Out! | `weilbyte.snapout` | ⚪ Unknown |
| Social Interface | `dimonsever000.socialinterface.specific` | ⚪ Unknown |
| Survival Tools Lite | `skyarkhangel.survivaltoolslite` | ⚪ Unknown |
| Take It To Storage! | `legodude17.htsb` | ⚪ Unknown |
| TD Find Lib | `uuugggg.tdfindlib` | ⚪ Unknown |
| TDS Bug Fixes | `uuugggg.tdsbugfixes` | ⚪ Unknown |
| Tech Advancing | `ghxx.techadvancing` | ⚪ Unknown |
| Toggleable Overlays | `owlchemist.toggleableoverlays` | ⚪ Unknown |
| Toggleable Readouts | `owlchemist.toggleablereadouts` | ⚪ Unknown |
| VanillaOptimizations | `pirateby.vanillaoptimizations` | ⚪ Unknown |
| WealthWatcher | `pirateby.wealthwatcherlite` | ⚪ Unknown |
| Weapon degradation | `skyarkhangel.degradation` | ⚪ Unknown |
| What's Missing? | `revolus.whatsmissing` | ⚪ Unknown |
| What's That Mod | `co.uk.epicguru.whatsthatmod` | ⚪ Unknown |
| While You Are Nearby | `puremj.mjrimmods.whileyouarenearby` | ⚪ Unknown |
| World Map Beautification Project | `odeum.wmbp` | ⚪ Unknown |
| Yayo's Animation (Continued) | `com.yayo.yayoani.continued` | ⚪ Unknown |

## Optional packages shipped with HSK

The pinned HSK snapshot ships these packages. The stock HSK load order and Quicktest leave them inactive.

| Package | Package ID | Status |
| --- | --- | --- |
| [O21] WikiRim (Continued) | `mlie.wikirim` | ⚪ Unknown |
| A Dog Said... Animal Prosthetics | `spoonshortage.adogsaidanimalprosthetics` | ⚪ Unknown |
| Better Pawn Control | `voult.betterpawncontrol` | ⚪ Unknown |
| Better Pyromania | `aelanna.betterpyromania` | ⚪ Unknown |
| Better Relationship Value (Continued) | `alfie.betterrelationshipvaluecontinued` | ⚪ Unknown |
| Childhood Backstories | `zylle.childboodbackstories` | ⚪ Unknown |
| Christmasnoids | `christmasnoids.hsk` | ⚪ Unknown |
| Cleaning Priority (Continued) | `mlie.cleaningpriority` | ⚪ Unknown |
| Colonists Are Not Zergling小人可不是小狗 (1.5) | `grimoireofalice.colonistsarenotzergling` | ⚪ Unknown |
| Custom Prisoner Interactions | `mlie.customprisonerinteractions` | ⚪ Unknown |
| Cybernetic Organism and Neural Network | `doug.conn` | ⚪ Unknown |
| Days Matter (fork) | `wiseclock.ac.daysmatter` | ⚪ Unknown |
| Enter Here | `mlie.enterhere` | ⚪ Unknown |
| Faster raids progression | `arpomo6.hmpc.fasterraidsprogression` | ⚪ Unknown |
| Go Explore! | `albion.goexplore` | ⚪ Unknown |
| Healer Mech Serum Choice | `syrus.hmschoice` | ⚪ Unknown |
| HMC advanced mineral scanner | `skyarkhangel.mineralscanner` | ⚪ Unknown |
| HMC Biomes | `arpomo6.hmc.biomes` | ⚪ Unknown |
| HMC Vile's Pre-Industrial Overhaul | `vitech.medievaloverhaul` | ⚪ Unknown |
| HMC weapon pack – USSR | `arpomo6.hmc.ussrwp` | ⚪ Unknown |
| Hunt for Me | `arandomkiwi.huntforme` | ⚪ Unknown |
| Industrial Rollers - Rimfactory Edition | `spdskatr.projectrimfactory.industrialrollers` | ⚪ Unknown |
| Infused | `notfood.infused` | ⚪ Unknown |
| Interaction Bubbles | `jaxe.bubbles` | ⚪ Unknown |
| Medical Tab - Forked | `tofudriver.medicaltabforked` | ⚪ Unknown |
| Possessions For Everyone | `nightmare.possessionsforeveryone` | ⚪ Unknown |
| RuntimeGC [1.4] | `trinity.runtimegcfixed` | ⚪ Unknown |
| RW - Node Tree | `rwnodetree.rwnodetree` | ⚪ Unknown |
| The enemy of my enemy is my friend | `arpomo6.hmpc.teomeimf` | ⚪ Unknown |
| Time Bombs | `glucocorticoid.timebombs` | ⚪ Unknown |
| Variety Matters Redux | `evyatar108.varietymattersimprovedredux` | ⚪ Unknown |
| ZiTools objects seeker (Unofficial) | `maxzicode.dws.zitools` | ⚪ Unknown |
