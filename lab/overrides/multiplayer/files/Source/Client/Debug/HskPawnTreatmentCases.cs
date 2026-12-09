using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Multiplayer.Client.Util;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> PawnTreatmentCases()
        {
            yield return ("mp-pawn-entity-cancel-capture", run => run.CancelContainment(transfer: false));
            yield return ("mp-pawn-entity-cancel-transfer", run => run.CancelContainment(transfer: true));
            yield return ("mp-entity-choose-transfer-platform", run => run.ChooseTransferPlatform());
            yield return ("mp-pawn-entity-study-toggle", run => run.ToggleEntityStudy());
            yield return ("mp-pawn-embryo-confirm-and-cancel", run => run.EmbryoConfirmation());
            yield return ("mp-pawn-ovum-order-and-cancel", run => run.OvumOrder());
            yield return ("mp-pawn-xenogerm-confirm-and-cancel", run => run.XenogermOrder());
            yield return ("mp-pawn-gene-extractor-direct-order", run => run.ExtractorOrder(confirm: false));
            yield return ("mp-pawn-gene-extractor-confirm-order", run => run.ExtractorOrder(confirm: true));
        }

        private Prepared CancelContainment(bool transfer)
        {
            var key = transfer ? "held-entity" : "entity";
            if (PawnOrderFixture(key) is not Pawn entity || entity.TryGetComp<CompHoldingPlatformTarget>() is not { } comp ||
                comp.targetHolder == null || comp.CurrentlyHeldOnPlatform != transfer)
                return Prepared.Skip("no-pending-containment-order");
            Thing selected = transfer ? comp.HeldPlatform : entity;
            string method = transfer ? "<CompGetGizmosExtra>b__34_2" : "<CompGetGizmosExtra>b__34_0";
            var originalHolder = comp.HeldPlatform;
            return SingleDeviceStep(selected, DeviceGizmo(1, selected, comp, method, comp.CompGetGizmosExtra,
                () => (comp.targetHolder == null && comp.HeldPlatform == originalHolder && !entity.Dead).ToString(), "True"));
        }

        private Prepared ToggleEntityStudy()
        {
            var sample = PawnOrderFixture("study-sample");
            if (sample?.TryGetComp<CompStudiable>() is not { } study || !study.Props.showToggleGizmo || !study.EverStudiable())
                return Prepared.Skip("no-researchable-anomaly-sample");
            bool original = study.studyEnabled;
            colonyCleanup.Add((() => study.studyEnabled != original, () => study.studyEnabled = original));
            return DeviceToggle(sample, study, "<CompGetGizmosExtra>b__48_1", study.CompGetGizmosExtra, () => study.studyEnabled);
        }

        private Prepared EmbryoConfirmation()
        {
            if (PawnOrderFixture("surrogate") is not Pawn { Spawned: true } patient ||
                PawnOrderFixture("embryo") is not HumanEmbryo { Spawned: true, implantTarget: null } embryo ||
                !embryo.CanImplantReport(patient).Accepted || PregnancyUtility.PregnancyChanceImplantEmbryo(patient) >= 1f)
                return Prepared.Skip("no-embryo-confirmation-path");

            IEnumerable<Bill_Medical> MatchingBills() => patient.BillStack.Bills.OfType<Bill_Medical>().Where(bill =>
                bill.uniqueRequiredIngredients?.Contains(embryo) == true);
            string BillIds() => string.Join(",", MatchingBills().Select(bill => $"{bill.loadID}:{bill.recipe.defName}:{bill.deleted}"));
            string confirmedBills = null;
            colonyCleanup.Add((() => embryo.implantTarget == patient || MatchingBills().Any(), () =>
            {
                foreach (var bill in MatchingBills().ToArray()) patient.BillStack.Delete(bill);
                embryo.implantTarget = null;
            }));
            var method = RegisteredLambda(typeof(HumanEmbryo), "CanImplantFloatOption", 1);
            return new Prepared(new Queue<Step>(new[]
            {
                ConfirmOrder(1, embryo, method, () => embryo.CanImplantFloatOption(patient, pawnAsLabel: true).action(),
                    () =>
                    {
                        confirmedBills = BillIds();
                        return MatchingBills().Count() == 1 && MatchingBills().Single().recipe == RecipeDefOf.ImplantEmbryo &&
                            embryo.implantTarget == patient;
                    }) with { Details = () => $"confirmed-bills={confirmedBills}" },
                DeviceGizmo(0, embryo, embryo, "<GetGizmos>b__11_2", embryo.GetGizmos,
                    () => $"{MatchingBills().Any()}/{embryo.implantTarget?.thingIDNumber ?? -1}/{embryo.Spawned}", "False/-1/True")
                    with { Details = () => $"confirmed-bills={confirmedBills}|remaining-bills={BillIds()}" },
            }), embryo.thingIDNumber);
        }

        private Prepared OvumOrder()
        {
            if (OrderFixture("mp-dlc-partner") is not Pawn { Spawned: true } pawn ||
                PawnOrderFixture("ovum") is not HumanOvum { Spawned: true, fertilizingMan: null } ovum ||
                !ovum.CanFertilizeReport(pawn).Accepted)
                return Prepared.Skip("no-available-ovum-and-fertilizing-pawn");
            var local = MpMethodUtil.GetLocalFunc(typeof(HumanOvum), "CanFertilizeFloatOption", localFunc: "TakeJob");
            RequireRegistration(local);
            bool Current() => pawn.CurJobDef == JobDefOf.FertilizeOvum && pawn.CurJob.targetA.Thing == ovum;
            colonyCleanup.Add((() => Current() || ovum.fertilizingMan == pawn, () =>
            {
                if (Current()) HskFullGameplay.StopFixtureJob(pawn);
                if (ovum.fertilizingMan == pawn) ovum.fertilizingMan = null;
            }));
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, local, () => () => UsingSelection(ovum, () => ovum.CanFertilizeFloatOption(pawn, pawnAsLabel: true).action()),
                    () => (Current() && ovum.fertilizingMan == pawn).ToString(), "True",
                    TargetMatches: target => local.IsStatic ? target == null : target?.GetType() == local.DeclaringType),
                DeviceGizmo(0, ovum, ovum, "<GetGizmos>b__3_1", ovum.GetGizmos,
                    () => (!Current() && ovum.Spawned).ToString(), "True"),
            }), ovum.thingIDNumber);
        }

        private Prepared XenogermOrder()
        {
            if (PawnOrderFixture("surrogate") is not Pawn { Spawned: true } patient ||
                PawnOrderFixture("xenogerm") is not Xenogerm { Spawned: true, targetPawn: null } germ || germ.geneSet == null)
                return Prepared.Skip("no-xenogerm-and-recipient");
            IEnumerable<Bill> MatchingBills() => patient.BillStack.Bills.Where(bill => bill.recipe == RecipeDefOf.ImplantXenogerm && bill.xenogerm == germ);
            bool HasBill() => MatchingBills().Any();
            colonyCleanup.Add((() => HasBill() || germ.targetPawn == patient, () =>
            {
                foreach (var bill in MatchingBills().ToArray()) patient.BillStack.Delete(bill);
                if (germ.targetPawn == patient) germ.targetPawn = null;
            }));
            var method = RegisteredLambda(typeof(Xenogerm), nameof(Xenogerm.SetTargetPawn), 1);
            return new Prepared(new Queue<Step>(new[]
            {
                ConfirmOrder(1, germ, method, () => germ.SetTargetPawn(patient), () => HasBill() && germ.targetPawn == patient),
                DeviceGizmo(0, germ, germ, "<GetGizmos>b__16_2", germ.GetGizmos,
                    () => (!HasBill() && germ.targetPawn == null && germ.Spawned).ToString(), "True"),
            }), germ.thingIDNumber);
        }

        private Prepared ExtractorOrder(bool confirm)
        {
            if (PawnOrderFixture(confirm ? "confirm-extractor" : "extractor") is not Building_GeneExtractor
                { Spawned: true, Working: false, SelectedPawn: null } extractor)
                return Prepared.Skip("extractor-missing-or-occupied");
            if (PawnOrderFixture(confirm ? "donor" : "direct-donor") is not Pawn { Spawned: true, Downed: false } donor)
                return Prepared.Skip("extractor-donor-unavailable");
            var acceptance = extractor.CanAcceptPawn(donor);
            if (!acceptance.Accepted) return Prepared.Skip("extractor-donor-rejected:" + acceptance.Reason);
            if (donor.health.hediffSet.HasHediff(HediffDefOf.XenogermReplicating) != confirm)
                return Prepared.Skip("extractor-donor-regrowth-mismatch");
            bool Selected() => extractor.SelectedPawn == donor && !extractor.Working &&
                donor.jobs.AllJobs().Any(job => job.def == JobDefOf.EnterBuilding && job.targetA.Thing == extractor);
            bool HasEnterJob() => donor.jobs.AllJobs().Any(job => job.def == JobDefOf.EnterBuilding && job.targetA.Thing == extractor);
            colonyCleanup.Add((() => extractor.SelectedPawn == donor || HasEnterJob(), () =>
            {
                if (HasEnterJob()) HskFullGameplay.StopFixtureJob(donor);
                if (extractor.SelectedPawn == donor) extractor.SelectedPawn = null;
            }));
            if (confirm)
            {
                var callback = RegisteredLambda(typeof(Building_GeneExtractor), "SelectPawn", 0);
                return SingleDeviceStep(extractor, ConfirmOrder(0, extractor, callback, () => extractor.SelectPawn(donor), Selected));
            }
            var method = Command(typeof(Building_Enterable), "SelectPawn");
            return SingleDeviceStep(extractor, new Step(players[1], extractor, method,
                () => () => UsingSelection(extractor, () => extractor.SelectPawn(donor)), () => Selected().ToString(), "True"));
        }

        private Step ConfirmOrder(int peer, Thing selected, MethodInfo method, Action open, Func<bool> accepted) =>
            new(players[peer], null, method, () => () => UsingSelection(selected, () =>
            {
                var existing = Find.WindowStack.Windows.ToHashSet();
                open();
                var dialog = Find.WindowStack.Windows.OfType<Dialog_MessageBox>().SingleOrDefault(window => !existing.Contains(window));
                if (dialog == null) throw new InvalidOperationException($"No confirmation dialog for {method.Name}.");
                try
                {
                    if (dialog.buttonAAction?.Method != method)
                        throw new InvalidOperationException($"No matching confirmation action for {method.Name}.");
                    dialog.buttonAAction();
                }
                finally
                {
                    dialog.Close(doCloseSound: false);
                }
            }), () => accepted().ToString(), "True", TargetMatches: target => target?.GetType() == method.DeclaringType);
    }
}
