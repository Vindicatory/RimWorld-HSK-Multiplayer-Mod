using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> DlcSettingCases()
        {
            yield return ("mp-dryad-caste", run => run.DryadCasteSetting());
            yield return ("mp-dryad-connection-threshold", run => run.CompSetting<CompTreeConnection>("tree",
                SyncFields.SyncDesiredTreeConnectionStrength, Alternate(0.65f, 0.8f)));
            yield return ("mp-pen-auto-cut", run => run.CompSetting<CompAutoCut>("pen",
                SyncFields.SyncAutocutCompToggle, Toggle));
            yield return ("mp-neural-supercharger-auto-use", run => run.CompSetting<CompNeuralSupercharger>("supercharger",
                SyncFields.SyncNeuralSuperchargerMode,
                Alternate(CompNeuralSupercharger.AutoUseMode.NoAutoUse, CompNeuralSupercharger.AutoUseMode.AutoUseForEveryone)));

            yield return ("mp-gene-resource-slider", run => run.HemogenSetting(SyncFields.SyncGeneGizmoResource, true, Alternate(0.25f, 0.75f)));
            yield return ("mp-gene-resource-target", run => run.HemogenSetting(SyncFields.SyncGeneResource, false, Alternate(0.3f, 0.5f)));
            yield return ("mp-gene-hemogen-packs", run => run.HemogenSetting(SyncFields.SyncGeneHemogenAllowed, false, Toggle));
            yield return ("mp-genebank-auto-load", run => run.CompSetting<CompGenepackContainer>("gene-bank",
                SyncFields.SyncGeneHolderAllowAll, Toggle));
            yield return ("mp-mech-recharge-thresholds", run => run.MechRechargeSetting());
            yield return ("mp-mech-auto-repair", run => run.CompSetting<CompMechRepairable>("carrier",
                SyncFields.SyncMechAutoRepair, Toggle));
            yield return ("mp-mech-carrier-slider", run => run.CarrierSetting(true));
            yield return ("mp-mech-carrier-fill-limit", run => run.CarrierSetting(false));

            yield return ("mp-anomaly-study-enabled", run => run.CompSetting<CompStudiable>("obelisk",
                SyncFields.SyncStudiableCompEnabled, Toggle));
            yield return ("mp-anomaly-containment-mode", run => run.CompSetting<CompHoldingPlatformTarget>("entity",
                SyncFields.SyncEntityContainmentMode, Alternate(EntityContainmentMode.Study, EntityContainmentMode.MaintainOnly)));
            yield return ("mp-anomaly-extract-bioferrite", run => run.CompSetting<CompHoldingPlatformTarget>("entity",
                SyncFields.SyncExtractBioferrite, Toggle));
            yield return ("mp-anomaly-activity-slider", run => run.ActivitySliderSetting());
            yield return ("mp-anomaly-suppression-threshold", run => run.CompSetting<CompActivity>("obelisk",
                SyncFields.SyncActivityCompTarget, Alternate(0.6f, 0.7f)));
            yield return ("mp-anomaly-suppression-enabled", run => run.CompSetting<CompActivity>("obelisk",
                SyncFields.SyncActivityCompSuppression, Toggle));
        }

        private Thing SettingFixture(string key) => OrderFixture("mp-setting-" + key);

        private IEnumerable<Thing> ActiveDlcSettingFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-setting-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Prepared CompSetting<T>(string key, ISyncField field, Func<object, object> change) where T : ThingComp
        {
            var thing = SettingFixture(key);
            return thing?.TryGetComp<T>() is { } comp
                ? WatchedSetting(field, comp, change, thing.thingIDNumber)
                : Prepared.Skip("no-setting-fixture:" + key);
        }

        private Prepared DryadCasteSetting()
        {
            var tree = SettingFixture("tree");
            var carrier = DefDatabase<GauranlenTreeModeDef>.GetNamedSilentFail("Carrier");
            var clawer = DefDatabase<GauranlenTreeModeDef>.GetNamedSilentFail("Clawer");
            return tree?.TryGetComp<CompTreeConnection>() is { } comp && carrier != null && clawer != null
                ? WatchedSetting(SyncFields.SyncDryadCaste, comp, Alternate(carrier, clawer), tree.thingIDNumber)
                : Prepared.Skip("no-dryad-caste-fixture");
        }

        private Prepared HemogenSetting(ISyncField field, bool slider, Func<object, object> change)
        {
            if (SettingFixture("mechanitor") is not Pawn pawn || pawn.genes?.GetFirstGeneOfType<Gene_Hemogen>() is not { Active: true } gene)
                return Prepared.Skip("no-hemogen-gene-fixture");
            if (!slider)
                return WatchedSetting(field, gene, change, pawn.thingIDNumber);
            if (gene.def.resourceGizmoType == null)
                return Prepared.Skip("no-hemogen-resource-slider");
            gene.gizmo ??= (GeneGizmo_Resource)Activator.CreateInstance(gene.def.resourceGizmoType, gene,
                gene.DrainGenes, gene.BarColor, gene.BarHighlightColor);
            return WatchedSetting(field, gene.gizmo, change, pawn.thingIDNumber);
        }

        private Prepared MechRechargeSetting()
        {
            if (SettingFixture("mechanitor") is not Pawn { mechanitor.controlGroups.Count: > 0 } pawn)
                return Prepared.Skip("no-mechanitor-control-group-fixture");
            var group = pawn.mechanitor.controlGroups[0];
            return WatchedSetting(SyncFields.SyncMechRechargeThresholds, group,
                Alternate(new FloatRange(0.25f, 0.75f), new FloatRange(0.3f, 0.8f)), pawn.thingIDNumber);
        }

        private Prepared CarrierSetting(bool slider)
        {
            var thing = SettingFixture("carrier");
            if (thing?.TryGetComp<CompMechCarrier>() is not { } carrier || carrier.Props.maxIngredientCount < 2)
                return Prepared.Skip("no-mech-carrier-fixture");
            if (!slider)
                return WatchedSetting(SyncFields.SyncMechCarrierMaxToFill, carrier,
                    Alternate(carrier.Props.maxIngredientCount / 2, carrier.Props.maxIngredientCount), thing.thingIDNumber);
            carrier.gizmo ??= new MechCarrierGizmo(carrier);
            return WatchedSetting(SyncFields.SyncMechCarrierGizmoTargetValue, carrier.gizmo, Alternate(0.5f, 0.75f), thing.thingIDNumber);
        }

        private Prepared ActivitySliderSetting()
        {
            var thing = SettingFixture("obelisk");
            if (thing?.TryGetComp<CompActivity>() is not { } comp)
                return Prepared.Skip("no-anomaly-activity-fixture");
            comp.gizmo ??= new ActivityGizmo(comp.parent);
            return WatchedSetting(SyncFields.SyncActivityGizmoTarget, comp.gizmo,
                Alternate(0.55f, 0.75f), thing.thingIDNumber);
        }
    }
}
