using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Multiplayer.Client.Patches;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ColonyControlCases()
        {
            yield return ("mp-controls-colonist-bar-order", run => run.ColonistBarOrder());
            yield return ("mp-controls-power-reconnect", run => run.ReconnectPower());
            yield return ("mp-controls-atmospheric-heater-reset", run => run.ResetAtmosphericHeater());
            yield return ("mp-controls-group-fuel-slider", run => run.FuelSlider());
            yield return ("mp-controls-growing-zone-crop-selection", run => run.SelectCrop());
            yield return ("mp-controls-mint-menu-crop-selection", run => run.SelectCrop(mintMenu: true));
            yield return ("mp-controls-scanner-mineral-selection", run => run.SelectMineral());
            yield return ("mp-controls-glower-color", run => run.SetLightColor());
            yield return ("mp-controls-glower-paste", run => run.PasteLightColor());
            yield return ("mp-controls-glower-darklight", run => run.SwitchDarklight());
            yield return ("mp-controls-wind-turbine-cut", run => run.CutTurbinePlants());
            yield return ("mp-controls-cut-blighted-plants", run => run.CutBlight());
            yield return ("mp-controls-clear-priority-work", run => run.ClearPriorityWork());
            yield return ("mp-controls-changing-childcare-feeder", run => run.ChangeAutofeeder());
            yield return ("mp-controls-fuse-start", run => run.StartFuse());
            yield return ("mp-controls-biosculpter-nutrition", run => run.BiosculpterNutrition());
            yield return ("mp-controls-biosculpter-interrupt", run => run.InterruptBiosculpter());
            yield return ("mp-controls-biosculpter-age-reversal", run => run.BiosculpterAgeReversalPolicy());
            yield return ("mp-controls-mech-carrier-deploy", run => run.DeployCarrierMechs());
            yield return ("mp-controls-stock-turret-target", run => run.StockTurretTarget());
            yield return ("mp-controls-stock-turret-hold-fire", run => run.StockTurretHoldFire());
            yield return ("mp-controls-stock-mortar-extract", run => run.ExtractMortarShell());
        }

        private Thing ControlFixture(string key) => OrderFixture("mp-controls-" + key);

        private IEnumerable<Thing> ActiveColonyControlFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-controls-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Prepared ReconnectPower()
        {
            var building = ControlFixture("reconnect");
            if (building?.TryGetComp<CompPower>() is not { } power ||
                ControlFixture("wire-a")?.TryGetComp<CompPower>() is not { PowerNet: not null } first ||
                ControlFixture("wire-b")?.TryGetComp<CompPower>() is not { PowerNet: not null } second || first.PowerNet == second.PowerNet)
                return Prepared.Skip("no-two-power-networks");
            var prior = power.connectParent;
            if (prior != first && prior != second) return Prepared.Skip("connector-not-on-test-network");
            var expected = prior == first ? second : first;
            return SingleDeviceStep(building, InvokeStep(1, power, Command(typeof(CompPower), "TryManualReconnect"),
                () => Array.Empty<object>(), () => (power.connectParent == expected && power.PowerNet == expected.PowerNet).ToString(), "True"));
        }

        private Prepared ResetAtmosphericHeater()
        {
            var building = ControlFixture("heater");
            return building?.TryGetComp<Comp_AtmosphericHeater>() is { TargetTemperature: 36f } heater
                ? SingleDeviceStep(building, DeviceGizmo(1, building, heater, "<CompGetGizmosExtra>b__20_0", heater.CompGetGizmosExtra,
                    () => (heater.TargetTemperature == 21f).ToString(), "True"))
                : Prepared.Skip("no-adjusted-atmospheric-heater");
        }

        private Prepared FuelSlider()
        {
            var building = ControlFixture("fuel-a");
            if (building?.TryGetComp<CompRefuelable>() is not { } first ||
                ControlFixture("fuel-b")?.TryGetComp<CompRefuelable>() is not { } second ||
                ControlFixture("fuel-control")?.TryGetComp<CompRefuelable>() is not { } control)
                return Prepared.Skip("no-group-of-refuelable-buildings");
            int fuel = (int)Math.Min(first.Props.fuelCapacity, second.Props.fuelCapacity) / 2;
            if (fuel == first.TargetFuelLevel && fuel == second.TargetFuelLevel) fuel++;
            float unchanged = control.TargetFuelLevel;
            var method = RegisteredLambda(typeof(Command_SetTargetFuelLevel), nameof(Command_SetTargetFuelLevel.ProcessInput), 2);
            return SingleDeviceStep(building, new Step(players[1], null, method, () => () => UsingSelection(new object[] { building, second.parent }, () =>
            {
                var command = new Command_SetTargetFuelLevel { refuelable = first };
                command.InheritInteractionsFrom(new Command_SetTargetFuelLevel { refuelable = second });
                DriveWindow<Dialog_Slider>(() => command.ProcessInput(new Event { type = EventType.MouseDown }), dialog =>
                {
                    if (dialog.confirmAction?.Method != method) throw new InvalidOperationException("No registered fuel slider callback.");
                    dialog.confirmAction(fuel);
                });
            }), () => (first.TargetFuelLevel == fuel && second.TargetFuelLevel == fuel && control.TargetFuelLevel == unchanged).ToString(),
                "True", TargetMatches: target => target?.GetType() == method.DeclaringType));
        }

        private Prepared SelectCrop(bool mintMenu = false)
        {
            if (FacilityGrowingZone is not { } zone) return Prepared.Skip("no-test-growing-zone");
            var oldCrop = zone.GetPlantDefToGrow();
            var newCrop = PlantUtility.ValidPlantTypesForGrowers(new List<IPlantToGrowSettable> { zone })
                .Where(def => def != oldCrop && def.plant.sowMinSkill == 0 && Command_SetPlantToGrow.IsPlantAvailable(def, map))
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (newCrop == null) return Prepared.Skip("no-unlocked-alternative-crop");
            if (mintMenu)
            {
                var mintCommand = HskMintPlantSync.Command;
                if (mintCommand == null) return Prepared.Skip("no-mint-plant-menu");
                RequireRegistration(mintCommand);
                return new Prepared(new Queue<Step>(new[]
                {
                    InvokeStep(1, null, mintCommand, () => new object[] { zone, newCrop },
                        () => zone.GetPlantDefToGrow().defName, newCrop.defName),
                    InvokeStep(0, null, mintCommand, () => new object[] { zone, oldCrop },
                        () => zone.GetPlantDefToGrow().defName, oldCrop.defName),
                }), -1);
            }
            var method = RegisteredLambda(typeof(Command_SetPlantToGrow), nameof(Command_SetPlantToGrow.ProcessInput), 2);
            return new Prepared(new Queue<Step>(new[]
            {
                FloatingChoice(1, new object[] { zone }, method,
                    () => HskMintPlantSync.OpenVanillaMenu(() =>
                        new Command_SetPlantToGrow { settable = zone }.ProcessInput(new Event { type = EventType.MouseDown })),
                    newCrop.LabelCap, () => zone.GetPlantDefToGrow() == newCrop),
            }), -1);
        }

        private Prepared ColonistBarOrder()
        {
            var pawns = map.mapPawns.FreeColonistsSpawned.Where(p => p.playerSettings != null)
                .OrderBy(p => p.playerSettings.displayOrder).ThenBy(p => p.thingIDNumber).ToList();
            if (pawns.Count < 2) return Prepared.Skip("need-two-colonists");
            var reversed = Enumerable.Reverse(pawns).ToList();
            var command = Command(typeof(HskColonistBarOrder), nameof(HskColonistBarOrder.ApplyOrder));
            string Ids(IEnumerable<Pawn> group) => string.Join(",", group.Select(p => p.thingIDNumber));
            string Current() => Ids(PlayerPawnsDisplayOrderUtility.InOrder(pawns));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, command, () => new object[] { reversed }, Current, Ids(reversed)),
                InvokeStep(0, null, command, () => new object[] { pawns }, Current, Ids(pawns)),
            }), -1);
        }

        private Prepared SelectMineral()
        {
            var building = ControlFixture("scanner-a");
            if (building?.TryGetComp<CompLongRangeMineralScanner>() is not { } scanner ||
                ControlFixture("scanner-b")?.TryGetComp<CompLongRangeMineralScanner>() is not { } second ||
                ControlFixture("scanner-control")?.TryGetComp<CompLongRangeMineralScanner>() is not { } control ||
                GenStepDefOf.PreciousLump.genStep is not GenStep_PreciousLump lump)
                return Prepared.Skip("no-mineral-scanner-group");
            var newRock = lump.mineables.FirstOrDefault(def => def != scanner.targetMineable && def != second.targetMineable &&
                def.building.mineableThing != null);
            if (newRock == null) return Prepared.Skip("no-alternative-mineral");
            var unchanged = control.targetMineable;
            var method = RegisteredLambda(typeof(CompLongRangeMineralScanner), nameof(CompLongRangeMineralScanner.CompGetGizmosExtra), 1);
            return SingleDeviceStep(building, FloatingChoice(0, new object[] { building, second.parent }, method,
                () => scanner.CompGetGizmosExtra().OfType<Command_Action>().Single(command => !command.Disabled &&
                    command.defaultLabel.StartsWith("CommandSelectMineralToScanFor".Translate().ToString(), StringComparison.Ordinal)).action(),
                newRock.building.mineableThing.LabelCap,
                () => scanner.targetMineable == newRock && second.targetMineable == newRock && control.targetMineable == unchanged));
        }

        private Prepared SetLightColor()
        {
            var building = ControlFixture("lamp-a");
            if (building?.TryGetComp<CompGlower>() is not { } light) return Prepared.Skip("no-controllable-lamp");
            var initial = light.glowColorOverride;
            var next = new ColorInt(222, 73, 29, 255);
            var method = Command(typeof(CompGlower), "SetGlowColorInternal");
            Step Set(int peer, ColorInt? color) => InvokeStep(peer, light, method, () => new object[] { color },
                () => (light.glowColorOverride == color).ToString(), "True");
            return new Prepared(new Queue<Step>(new[] { Set(1, next), Set(0, initial) }), building.thingIDNumber);
        }

        private Prepared PasteLightColor()
        {
            var building = ControlFixture("lamp-a");
            if (building?.TryGetComp<CompGlower>() is not { } first || ControlFixture("lamp-b")?.TryGetComp<CompGlower>() is not { } second ||
                ControlFixture("lamp-control")?.TryGetComp<CompGlower>() is not { } control)
                return Prepared.Skip("no-lamps-for-multiselect");
            var clipboard = new ColorInt(240, 65, 35, 255);
            Color.RGBToHSV(clipboard.ProjectToColor32, out float hue, out float saturation, out _);
            var expectedFirst = first.GlowColor;
            var expectedSecond = second.GlowColor;
            expectedFirst.SetHueSaturation(hue, saturation);
            expectedSecond.SetHueSaturation(hue, saturation);
            var unchanged = control.GlowColor;
            var method = RegisteredLambda(typeof(CompGlower), nameof(CompGlower.CompGetGizmosExtra), 2);
            return SingleDeviceStep(building, GlowerGroupStep(1, first, second, method,
                () => first.GlowColor == expectedFirst && second.GlowColor == expectedSecond && control.GlowColor == unchanged, clipboard));
        }

        private Prepared SwitchDarklight()
        {
            var building = ControlFixture("lamp-a");
            if (!ModsConfig.IdeologyActive || building?.TryGetComp<CompGlower>() is not { Props.darklightToggle: true } first ||
                ControlFixture("lamp-b")?.TryGetComp<CompGlower>() is not { Props.darklightToggle: true } second ||
                ControlFixture("lamp-control")?.TryGetComp<CompGlower>() is not { } control ||
                DarklightUtility.IsDarklight(first.GlowColor.ToColor) || DarklightUtility.IsDarklight(second.GlowColor.ToColor))
                return Prepared.Skip("no-pair-of-normal-darklight-capable-lamps");
            var unchanged = control.GlowColor;
            var method = RegisteredLambda(typeof(CompGlower), nameof(CompGlower.CompGetGizmosExtra), 3);
            return new Prepared(new Queue<Step>(new[]
            {
                GlowerGroupStep(1, first, second, method, () => DarklightUtility.IsDarklight(first.GlowColor.ToColor) &&
                    DarklightUtility.IsDarklight(second.GlowColor.ToColor) && control.GlowColor == unchanged),
                GlowerGroupStep(0, first, second, method, () => first.glowColorOverride == null &&
                    second.glowColorOverride == null && control.GlowColor == unchanged),
            }), building.thingIDNumber);
        }

        private Step GlowerGroupStep(int peer, CompGlower first, CompGlower second, MethodInfo method, Func<bool> check,
            ColorInt? clipboard = null) => new(players[peer], null, method, () => () =>
            UsingSelection(new object[] { first.parent, second.parent }, () =>
            {
                var previousColor = CompGlower.ColorClipboard;
                bool editable = DebugSettings.editableGlowerColors;
                try
                {
                    if (clipboard != null)
                    {
                        CompGlower.ColorClipboard = clipboard;
                        DebugSettings.editableGlowerColors = true;
                    }
                    first.CompGetGizmosExtra().OfType<Command_Action>().Single(command => !command.Disabled && command.action?.Method == method).action();
                }
                finally
                {
                    CompGlower.ColorClipboard = previousColor;
                    DebugSettings.editableGlowerColors = editable;
                }
            }), () => check().ToString(), "True", TargetMatches: target => target?.GetType() == method.DeclaringType);

        private Step FloatingChoice(int peer, object[] selection, MethodInfo method, Action open, string label, Func<bool> check) =>
            new(players[peer], null, method, () => () => UsingSelection(selection, () => DriveWindow<FloatMenu>(open, menu =>
                menu.options.Single(option => option.action?.Method == method && option.Label == label).action())),
                () => check().ToString(), "True", TargetMatches: target => target?.GetType() == method.DeclaringType);

        private static void DriveWindow<T>(Action open, Action<T> use) where T : Window
        {
            var previous = Find.WindowStack.Windows.ToHashSet();
            open();
            var window = Find.WindowStack.Windows.OfType<T>().Single(candidate => !previous.Contains(candidate));
            try { use(window); }
            finally { window.Close(doCloseSound: false); }
        }

        private Prepared CutTurbinePlants()
        {
            var wind = ControlFixture("wind");
            if (wind?.TryGetComp<CompAutoCutWindTurbine>() is not { CanDesignatePlants: true } cutter ||
                ControlFixture("wind-plant") is not Plant { Spawned: true } plant || HasCutDesignation(plant))
                return Prepared.Skip("no-cuttable-plant-in-turbine-area");
            PreserveCutDesignations(cutter.GetAutoCutCells().Where(cell => cell.InBounds(map))
                .SelectMany(cell => cell.GetThingList(map).OfType<Plant>()));
            return SingleDeviceStep(wind, InvokeStep(1, cutter, Command(typeof(CompAutoCut), nameof(CompAutoCut.DesignatePlantsToCut)),
                () => Array.Empty<object>(), () => HasCutDesignation(plant).ToString(), "True"));
        }

        private Prepared CutBlight()
        {
            if (ControlFixture("blighted-a") is not Plant { Blighted: true } first ||
                ControlFixture("blighted-b") is not Plant { Blighted: true } second || ControlFixture("healthy") is not Plant { Blighted: false } healthy ||
                HasCutDesignation(first) || HasCutDesignation(second) || HasCutDesignation(healthy))
                return Prepared.Skip("no-blighted-and-healthy-plant-fixtures");
            PreserveCutDesignations(map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).OfType<Plant>().Where(plant => plant.Blighted));
            return SingleDeviceStep(first, DeviceGizmo(0, first, first, "<GetGizmos>b__110_0", first.GetGizmos,
                () => (HasCutDesignation(first) && HasCutDesignation(second) && !HasCutDesignation(healthy)).ToString(), "True"));
        }

        private bool HasCutDesignation(Plant plant) => map.designationManager.DesignationOn(plant, DesignationDefOf.CutPlant) != null;

        private void PreserveCutDesignations(IEnumerable<Plant> plants)
        {
            var originallyClear = plants.Where(plant => !HasCutDesignation(plant)).Distinct().ToArray();
            IEnumerable<Designation> Added() => originallyClear.Where(plant => plant.Spawned)
                .Select(plant => map.designationManager.DesignationOn(plant, DesignationDefOf.CutPlant)).Where(mark => mark != null);
            colonyCleanup.Add((() => Added().Any(), () =>
            {
                foreach (var mark in Added().ToArray()) map.designationManager.RemoveDesignation(mark);
            }));
        }

        private Prepared ClearPriorityWork()
        {
            if (ControlFixture("priority-worker") is not Pawn { Spawned: true, Drafted: false } pawn ||
                pawn.mindState.priorityWork is not { IsPrioritized: true } work || pawn.CurJob is not { playerForced: true } oldJob)
                return Prepared.Skip("no-forced-priority-work");
            int orderId = oldJob.loadID;
            bool canInterrupt = pawn.jobs.IsCurrentJobPlayerInterruptible();
            string Read() => $"{work.Cell.IsValid}/{pawn.jobs.jobQueue.AnyPlayerForced}/{pawn.CurJob?.loadID == orderId}";
            return SingleDeviceStep(pawn, DeviceGizmo(1, pawn, work, "<GetGizmos>b__17_0", work.GetGizmos, Read,
                $"False/False/{!canInterrupt}"));
        }

        private Prepared ChangeAutofeeder()
        {
            if (ControlFixture("infant") is not Pawn { Spawned: true } infant || !infant.DevelopmentalStage.Baby() ||
                OrderFixture("mp-pawn-order-worker") is not Pawn { Spawned: true } feeder ||
                OrderFixture("mp-pawn-order-resting") is not Pawn { Spawned: true } other)
                return Prepared.Skip("no-infant-and-two-feeders");
            var mind = infant.mindState;
            var original = mind.AutofeedSetting(feeder);
            var untouched = mind.AutofeedSetting(other);
            var next = original == AutofeedMode.Urgent ? AutofeedMode.Never : AutofeedMode.Urgent;
            var method = Command(typeof(Pawn_MindState), nameof(Pawn_MindState.SetAutofeeder));
            Step Set(int peer, AutofeedMode mode) => InvokeStep(peer, mind, method, () => new object[] { feeder, mode },
                () => (mind.AutofeedSetting(feeder) == mode && mind.AutofeedSetting(other) == untouched).ToString(), "True");
            return new Prepared(new Queue<Step>(new[] { Set(1, next), Set(0, original) }), infant.thingIDNumber);
        }

        private Prepared StartFuse()
        {
            var item = ControlFixture("wick");
            if (item?.TryGetComp<CompExplosive>() is not { wickStarted: false } fuse || fuse.ExplosiveRadius() <= 0f)
                return Prepared.Skip("no-unlit-explosive-fixture");
            return SingleDeviceStep(item, InvokeStep(1, fuse, Command(typeof(CompExplosive), nameof(CompExplosive.StartWick)),
                () => new object[] { null }, () => (item.Spawned && fuse.wickStarted && fuse.Props.wickTicks.Includes(fuse.wickTicksLeft)).ToString(),
                "True") with { Details = () => $"fuse-ticks={fuse.wickTicksLeft}" });
        }

        private Prepared BiosculpterNutrition()
        {
            var building = ControlFixture("pod");
            return building?.TryGetComp<CompBiosculpterPod>() is { } pod
                ? DeviceToggle(building, pod, "<CompGetGizmosExtra>b__91_3", pod.CompGetGizmosExtra, () => pod.autoLoadNutrition)
                : Prepared.Skip("no-biosculpter-pod");
        }

        private Prepared InterruptBiosculpter()
        {
            var building = ControlFixture("pod");
            if (building?.TryGetComp<CompBiosculpterPod>() is not { Occupant: { } pawn, CurrentCycle: not null } pod)
                return Prepared.Skip("no-occupied-biosculpter-pod");
            var priorFilth = map.listerThings.ThingsOfDef(ThingDefOf.Filth_PodSlime).ToHashSet();
            IEnumerable<Thing> Slime() => map.listerThings.ThingsOfDef(ThingDefOf.Filth_PodSlime)
                .Where(thing => !priorFilth.Contains(thing) && thing.Position.InHorDistOf(building.InteractionCell, 2f));
            colonyCleanup.Add((() => Slime().Any(), () =>
            {
                foreach (var filth in Slime().ToArray()) filth.Destroy();
            }));
            return SingleDeviceStep(building, DeviceGizmo(0, building, pod, "<CompGetGizmosExtra>b__91_1", pod.CompGetGizmosExtra,
                () => (pod.Occupant == null && pod.CurrentCycle == null && pawn.Spawned && pawn.Map == map &&
                    pawn.health.hediffSet.HasHediff(HediffDefOf.BiosculptingSickness)).ToString(), "True"));
        }

        private Prepared DeployCarrierMechs()
        {
            if (SettingFixture("carrier") is not Pawn { Spawned: true } carrier ||
                carrier.TryGetComp<CompMechCarrier>() is not { MaxCanSpawn: > 0 } comp)
                return Prepared.Skip("no-stocked-mech-carrier");
            int amount = comp.MaxCanSpawn;
            int ingredients = comp.IngredientCount;
            var before = comp.spawnedPawns.ToHashSet();
            IEnumerable<Pawn> NewMechs() => comp.spawnedPawns.Where(pawn => !before.Contains(pawn) && !pawn.Destroyed);
            colonyCleanup.Add((() => NewMechs().Any(), () =>
            {
                foreach (var pawn in NewMechs().ToArray())
                {
                    HskFullGameplay.StopFixtureJob(pawn);
                    pawn.Destroy(DestroyMode.Vanish);
                }
                comp.spawnedPawns.RemoveAll(pawn => pawn.Destroyed);
            }));
            return SingleDeviceStep(carrier, InvokeStep(1, comp, Command(typeof(CompMechCarrier), nameof(CompMechCarrier.TrySpawnPawns)),
                () => Array.Empty<object>(), () => (NewMechs().Count() == amount && NewMechs().All(pawn => pawn.Spawned && pawn.Map == map &&
                    pawn.kindDef == comp.Props.spawnPawnKind && pawn.Faction == carrier.Faction) &&
                    comp.cooldownTicksRemaining == comp.Props.cooldownTicks &&
                    comp.IngredientCount == ingredients - amount * comp.Props.costPerPawn).ToString(), "True")
                with { Details = () => "mechs=" + string.Join(",", NewMechs().Select(pawn => pawn.thingIDNumber)) });
        }

        private Prepared StockTurretTarget()
        {
            if (ControlFixture("turret") is not Building_TurretGun { Spawned: true } turret || turret.HideForceTargetGizmo)
                return Prepared.Skip("no-stock-turret-with-target-controls");
            var verb = turret.AttackVerb;
            float searchRadius = Math.Min(48f, verb.verbProps.range);
            var cell = GenRadial.RadialCellsAround(turret.Position, searchRadius, false).FirstOrFallback(candidate =>
                candidate.InBounds(map) && candidate.Standable(map) && !candidate.Fogged(map) && candidate != turret.Position &&
                candidate.DistanceTo(turret.Position) >= verb.verbProps.EffectiveMinRange(candidate, turret) &&
                candidate.DistanceTo(turret.Position) <= verb.verbProps.range, IntVec3.Invalid);
            if (!cell.IsValid) return Prepared.Skip("no-valid-stock-turret-target-cell");
            var target = new LocalTargetInfo(cell);
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, turret, Command(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack)),
                    () => new object[] { target }, () => (turret.forcedTarget == target).ToString(), "True"),
                DeviceGizmo(0, turret, turret, "<GetGizmos>b__70_1", turret.GetGizmos, () => turret.forcedTarget.IsValid.ToString(), "False"),
            }), turret.thingIDNumber);
        }

        private Prepared StockTurretHoldFire() => ControlFixture("turret") is Building_TurretGun { CanToggleHoldFire: true } turret
            ? DeviceToggle(turret, turret, "<GetGizmos>b__70_2", turret.GetGizmos, () => turret.holdFire)
            : Prepared.Skip("no-stock-turret-with-hold-fire");

        private Prepared ExtractMortarShell()
        {
            if (ControlFixture("mortar") is not Building_TurretGun { Spawned: true, CanExtractShell: true } mortar ||
                mortar.gun.TryGetComp<CompChangeableProjectile>() is not { LoadedShell: { } shell } chamber)
                return Prepared.Skip("no-loaded-stock-mortar");
            var before = map.listerThings.ThingsOfDef(shell).ToHashSet();
            IEnumerable<Thing> Ejected() => map.listerThings.ThingsOfDef(shell).Where(thing => !before.Contains(thing) &&
                thing.Position.InHorDistOf(mortar.Position, 4f));
            colonyCleanup.Add((() => Ejected().Any(), () =>
            {
                foreach (var thing in Ejected().ToArray()) thing.Destroy();
            }));
            var method = Command(typeof(Building_TurretGun), "ExtractShell");
            return SingleDeviceStep(mortar, new Step(players[1], mortar, method, () => () => UsingSelection(mortar, () =>
                mortar.GetGizmos().OfType<Command_Action>().Single(command => !command.Disabled &&
                    command.defaultLabel == "CommandExtractShell".Translate().ToString()).action()),
                () => (!chamber.Loaded && Ejected().Sum(thing => thing.stackCount) == 1).ToString(), "True"));
        }
    }
}
