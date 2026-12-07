using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> DeviceActionCases()
        {
            yield return ("mp-gene-assembler-start-reset", run => run.StartAndResetAssembler());
            yield return ("mp-gene-extractor-cancel-running", run => run.CancelGeneExtraction());
            yield return ("mp-gene-extractor-cancel-load", run => run.CancelExtractorLoad());
            yield return ("mp-growth-vat-select-and-cancel", run => run.CancelVatLoad());
            yield return ("mp-growth-vat-cancel-growth", run => run.CancelVatGrowth());
            yield return ("mp-subcore-scanner-initialize-eject", run => run.InitializeAndEjectScanner());
            yield return ("mp-genepack-autoload-gizmo", run => run.GenepackAutoLoad());
            yield return ("mp-gene-assembler-eject-single-pack", run => run.EjectAssemblerGenepack());
            yield return ("mp-genebank-eject-all", run => run.EjectGenepacks());
            yield return ("mp-mech-auto-repair-gizmo", run => run.MechAutoRepairGizmo());
            yield return ("mp-atomizer-autoload-eject", run => run.AtomizerControls());
            yield return ("mp-deathrest-autowake-and-wake", run => run.DeathrestControls());
            yield return ("mp-health-surgery-bill", run => run.SurgeryBill());
            yield return ("mp-neural-supercharger-allow-guests", run => run.SuperchargerGuestGizmo());
            yield return ("mp-bioferrite-harvester-unload-eject", run => run.BioferriteHarvester());
            foreach (var scenario in MechanitorCommandCases()) yield return scenario;
            foreach (var scenario in HealthAndIdeologyCommandCases()) yield return scenario;
            foreach (var scenario in AdvancedActionCases()) yield return scenario;
            foreach (var scenario in SpecialTargetCases()) yield return scenario;
            foreach (var scenario in ShipLifecycleCases()) yield return scenario;
            foreach (var scenario in AnomalySelectionCases()) yield return scenario;
        }

        private Thing DeviceFixture(string key) => OrderFixture("mp-device-" + key);

        private IEnumerable<Thing> ActiveDeviceFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-device-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Prepared StartAndResetAssembler()
        {
            if (DeviceFixture("assembler") is not Building_GeneAssembler { Working: false } assembler ||
                DeviceFixture("bank-pack") is not Genepack pack || !assembler.GetGenepacks(true, false).Contains(pack))
                return Prepared.Skip("no-linked-gene-assembler-and-pack");
            const string label = "Quicktest genotype";
            var icon = XenotypeIconDefOf.Basic;
            var start = Command(typeof(Building_GeneAssembler), nameof(Building_GeneAssembler.Start));
            var stop = Command(typeof(Building_GeneAssembler), "Reset");
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, assembler, start, () => new object[] { new List<Genepack> { pack }, 0, label, icon },
                    () => (assembler.Working && assembler.genepacksToRecombine.SequenceEqual(new[] { pack }) &&
                        assembler.xenotypeName == label && assembler.iconDef == icon && assembler.architesRequired == 0).ToString(), "True"),
                InvokeStep(0, assembler, stop, () => Array.Empty<object>(),
                    () => (!assembler.Working && assembler.genepacksToRecombine.NullOrEmpty() && assembler.xenotypeName == null).ToString(), "True"),
            }), assembler.thingIDNumber);
        }

        private Prepared CancelGeneExtraction()
        {
            if (DeviceFixture("extractor-running") is not Building_GeneExtractor { Working: true } extractor ||
                DeviceFixture("extractor-occupant") is not Pawn { Dead: false } pawn || extractor.ContainedPawn != pawn)
                return Prepared.Skip("no-running-gene-extraction");
            var cancel = Command(typeof(Building_GeneExtractor), "Cancel");
            return SingleDeviceStep(extractor, InvokeStep(1, extractor, cancel, () => Array.Empty<object>(),
                () => (!extractor.Working && extractor.ContainedPawn == null && extractor.SelectedPawn == null &&
                    pawn.Spawned && pawn.Map == map && !pawn.Dead).ToString(), "True"));
        }

        private Prepared CancelExtractorLoad()
        {
            if (DeviceFixture("extractor-loading") is not Building_GeneExtractor { Working: false } extractor ||
                DeviceFixture("extractor-passenger") is not Pawn { Spawned: true } pawn || extractor.SelectedPawn != pawn)
                return Prepared.Skip("no-pending-extractor-load");
            return SingleDeviceStep(extractor, DeviceGizmo(0, extractor, extractor, "<GetGizmos>b__38_2", extractor.GetGizmos,
                () => (!extractor.Working && extractor.SelectedPawn == null && pawn.Spawned && pawn.Map == map).ToString(), "True"));
        }

        private Prepared CancelVatLoad()
        {
            if (DeviceFixture("vat-loading") is not Building_GrowthVat { Working: false } vat ||
                DeviceFixture("embryo") is not HumanEmbryo { Spawned: true } embryo || vat.selectedEmbryo != null)
                return Prepared.Skip("no-empty-vat-and-embryo");
            var select = Command(typeof(Building_GrowthVat), nameof(Building_GrowthVat.SelectEmbryo));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, vat, select, () => new object[] { embryo },
                    () => (vat.selectedEmbryo == embryo && embryo.implantTarget == vat && !vat.Working).ToString(), "True"),
                DeviceGizmo(0, vat, vat, "<GetGizmos>b__85_6", vat.GetGizmos,
                    () => (vat.selectedEmbryo == null && !vat.Working && embryo.Spawned).ToString(), "True"),
            }), vat.thingIDNumber);
        }

        private Prepared CancelVatGrowth()
        {
            if (DeviceFixture("vat-growing") is not Building_GrowthVat { Working: true } vat ||
                DeviceFixture("vat-child") is not Pawn { Dead: false } child || vat.SelectedPawn != child ||
                !vat.GetDirectlyHeldThings().Contains(child))
                return Prepared.Skip("no-occupied-growth-vat");
            return SingleDeviceStep(vat, DeviceGizmo(1, vat, vat, "<GetGizmos>b__85_1", vat.GetGizmos,
                () => (!vat.Working && vat.SelectedPawn == null && vat.GetDirectlyHeldThings().Count == 0 &&
                    child.Spawned && child.Map == map &&
                    (child.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.VatGrowing) is not { } growth ||
                        growth.TryGetComp<HediffComp_VatGrowing>()?.CompShouldRemove == true)).ToString(), "True",
                visibleLabel: "CommandCancelGrowth".Translate().ToString()));
        }

        private Prepared InitializeAndEjectScanner()
        {
            if (DeviceFixture("scanner") is not Building_SubcoreScanner { initScanner: false } scanner ||
                DeviceFixture("scanner-ingredient") is not { } item || !scanner.GetDirectlyHeldThings().Contains(item))
                return Prepared.Skip("no-idle-scanner-with-ingredient");
            var eject = Command(typeof(Building_SubcoreScanner), nameof(Building_SubcoreScanner.EjectContents));
            return new Prepared(new Queue<Step>(new[]
            {
                DeviceGizmo(1, scanner, scanner, "<GetGizmos>b__45_1", scanner.GetGizmos,
                    () => (scanner.initScanner && scanner.GetDirectlyHeldThings().Contains(item)).ToString(), "True"),
                InvokeStep(0, scanner, eject, () => Array.Empty<object>(),
                    () => (!scanner.initScanner && scanner.GetDirectlyHeldThings().Count == 0 && item.Spawned && item.Map == map).ToString(),
                    "True"),
            }), scanner.thingIDNumber);
        }

        private Prepared GenepackAutoLoad() => DeviceFixture("loose-pack") is Genepack { Spawned: true } pack
            ? DeviceToggle(pack, pack, "<GetGizmos>b__18_1", pack.GetGizmos, () => pack.AutoLoad)
            : Prepared.Skip("no-loose-genepack");

        private Prepared EjectGenepacks()
        {
            var building = DeviceFixture("gene-bank");
            if (building?.TryGetComp<CompGenepackContainer>() is not { } bank || DeviceFixture("bank-pack") is not Genepack pack ||
                !bank.GetDirectlyHeldThings().Contains(pack))
                return Prepared.Skip("no-loaded-device-gene-bank");
            var eject = Command(typeof(CompGenepackContainer), nameof(CompGenepackContainer.EjectContents));
            return SingleDeviceStep(building, InvokeStep(1, bank, eject, () => new object[] { map },
                () => (pack.Spawned && pack.Map == map && bank.GetDirectlyHeldThings().Count == 0).ToString(), "True"));
        }

        private Prepared MechAutoRepairGizmo() => SettingFixture("carrier") is Pawn { Spawned: true } pawn &&
            pawn.GetComp<CompMechRepairable>() is { } repairable
                ? DeviceToggle(pawn, repairable, "<CompGetGizmosExtra>b__3_1", repairable.CompGetGizmosExtra, () => repairable.autoRepair)
                : Prepared.Skip("no-repairable-player-mech");

        private Prepared AtomizerControls()
        {
            var building = DeviceFixture("atomizer");
            if (building?.TryGetComp<CompAtomizer>() is not { } atomizer || DeviceFixture("wastepack") is not { } wastepack ||
                !atomizer.GetDirectlyHeldThings().Contains(wastepack))
                return Prepared.Skip("no-loaded-atomizer");
            var steps = DeviceToggleSteps(building, atomizer, "<CompGetGizmosExtra>b__23_1",
                atomizer.CompGetGizmosExtra, () => atomizer.AutoLoad);
            steps.Enqueue(InvokeStep(1, atomizer, Command(typeof(CompAtomizer), "EjectContents"), () => Array.Empty<object>(),
                () => (atomizer.GetDirectlyHeldThings().Count == 0 && wastepack.Spawned && wastepack.Map == map).ToString(), "True"));
            return new Prepared(steps, building.thingIDNumber);
        }

        private Prepared DeathrestControls()
        {
            if (DeviceFixture("sleeper") is not Pawn { Spawned: true, Deathresting: true } sleeper ||
                sleeper.genes?.GetFirstGeneOfType<Gene_Deathrest>() is not { Active: true } deathrest)
                return Prepared.Skip("no-deathresting-pawn");
            var steps = DeviceToggleSteps(sleeper, deathrest, "<GetGizmos>b__58_2", deathrest.GetGizmos, () => deathrest.autoWake);
            steps.Enqueue(InvokeStep(1, deathrest, Command(typeof(Gene_Deathrest), nameof(Gene_Deathrest.Wake)), () => Array.Empty<object>(),
                () => (!sleeper.Deathresting && !sleeper.health.hediffSet.HasHediff(HediffDefOf.Deathrest)).ToString(), "True"));
            return new Prepared(steps, sleeper.thingIDNumber);
        }

        private Prepared SurgeryBill()
        {
            if (TestAnimal is not { } animal || RecipeDefOf.Sterilize == null || animal.health.hediffSet.HasHediff(HediffDefOf.Sterilized))
                return Prepared.Skip("no-surgery-bill-patient");
            var stack = animal.BillStack;
            IEnumerable<Bill> Operations() => stack.Bills.Where(bill => bill.recipe == RecipeDefOf.Sterilize);
            if (Operations().Any()) return Prepared.Skip("existing-surgery-bill");
            colonyCleanup.Add((() => Operations().Any(), () =>
            {
                foreach (var bill in Operations().ToArray()) stack.Delete(bill);
            }));
            var create = Command(typeof(HealthCardUtility), nameof(HealthCardUtility.CreateSurgeryBill));
            var delete = Command(typeof(BillStack), nameof(BillStack.Delete));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, create, () => new object[] { animal, RecipeDefOf.Sterilize, null, null, false },
                    () => (Operations().SingleOrDefault() is Bill_Medical { Part: null }).ToString(), "True"),
                InvokeStep(0, stack, delete, () => new object[] { Operations().Single() }, () => (!Operations().Any()).ToString(), "True"),
            }), animal.thingIDNumber);
        }

        private Prepared SuperchargerGuestGizmo()
        {
            var building = SettingFixture("supercharger");
            return building?.TryGetComp<CompNeuralSupercharger>() is { } comp
                ? DeviceToggle(building, comp, "<CompGetGizmosExtra>b__16_1", comp.CompGetGizmosExtra, () => comp.allowGuests)
                : Prepared.Skip("no-neural-supercharger");
        }

        private Prepared BioferriteHarvester()
        {
            if (DeviceFixture("harvester") is not Building_BioferriteHarvester { containedBioferrite: 4.5f } harvester)
                return Prepared.Skip("no-stocked-bioferrite-harvester");
            var previous = map.listerThings.ThingsOfDef(ThingDefOf.Bioferrite).ToHashSet();
            IEnumerable<Thing> Output() => map.listerThings.ThingsOfDef(ThingDefOf.Bioferrite).Where(thing =>
                !previous.Contains(thing) && thing.Position.InHorDistOf(harvester.Position, 4f));
            colonyCleanup.Add((() => Output().Any(), () =>
            {
                foreach (var thing in Output().ToArray()) thing.Destroy(DestroyMode.Vanish);
            }));
            var steps = DeviceToggleSteps(harvester, harvester, "<GetGizmos>b__31_1", harvester.GetGizmos, () => harvester.unloadingEnabled);
            steps.Enqueue(InvokeStep(1, harvester, Command(typeof(Building_BioferriteHarvester), "EjectContents"),
                () => Array.Empty<object>(), () => (harvester.containedBioferrite == 0.5f && Output().Sum(thing => thing.stackCount) == 4).ToString(),
                "True") with { Details = () => string.Join(",", Output().OrderBy(thing => thing.thingIDNumber)
                    .Select(thing => $"{thing.thingIDNumber}@{thing.Position.x},{thing.Position.z}")) });
            return new Prepared(steps, harvester.thingIDNumber);
        }

        private static Prepared SingleDeviceStep(Thing owner, Step step) =>
            new(new Queue<Step>(new[] { step }), owner.thingIDNumber);

        private Prepared DeviceToggle(Thing owner, object target, string method, Func<IEnumerable<Gizmo>> controls, Func<bool> read) =>
            new(DeviceToggleSteps(owner, target, method, controls, read), owner.thingIDNumber);

        private Queue<Step> DeviceToggleSteps(Thing owner, object target, string method, Func<IEnumerable<Gizmo>> controls, Func<bool> read) =>
            DeviceToggleSteps(new object[] { owner }, target, method, controls, read);

        private Queue<Step> DeviceToggleSteps(IReadOnlyList<object> selection, object target, string method,
            Func<IEnumerable<Gizmo>> controls, Func<bool> read)
        {
            bool original = read();
            var command = RegisteredGizmoMethod(target, method);
            return new Queue<Step>(new[]
            {
                GizmoStep(1, selection, target, command, controls, () => read().ToString(), (!original).ToString()),
                GizmoStep(0, selection, target, command, controls, () => read().ToString(), original.ToString()),
            });
        }

        private Step DeviceGizmo(int actor, Thing owner, object target, string member, Func<IEnumerable<Gizmo>> controls,
            Func<string> read, string expected, string visibleLabel = null) =>
            GizmoStep(actor, new object[] { owner }, target, RegisteredGizmoMethod(target, member), controls, read, expected, visibleLabel);

        private static MethodInfo RegisteredGizmoMethod(object target, string member)
        {
            var type = target.GetType();
            var method = AccessTools.Method(type, member) ?? throw new MissingMethodException(type.FullName, member);
            RequireRegistration(method);
            return method;
        }

        private Step GizmoStep(int actor, IReadOnlyList<object> selection, object target, MethodInfo method,
            Func<IEnumerable<Gizmo>> controls, Func<string> read, string expected, string visibleLabel = null) =>
            new(players[actor], target, method, () => () => UsingSelection(selection, () =>
            {
                var actions = controls().OfType<Command>().Where(command => !command.Disabled)
                    .Select(command => (command, action: command switch
                    {
                        Command_Action action => action.action,
                        Command_Toggle toggle => toggle.toggleAction,
                        _ => null,
                    }));
                var match = actions.Single(candidate => candidate.action != null &&
                    (candidate.action.GetInvocationList().Any(action => action.Method == method) ||
                        (visibleLabel != null && candidate.command.defaultLabel == visibleLabel)));
                match.action();
            }), read, expected);
    }
}
