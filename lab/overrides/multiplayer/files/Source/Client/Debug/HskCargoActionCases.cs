using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Persistent;
using RimWorld;
using UnityEngine;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> CargoActionCases()
        {
            yield return ("mp-grave-eject", run => run.EjectFixture<Building_Grave>("grave"));
            yield return ("mp-cryptosleep-eject", run => run.EjectFixture<Building_CryptosleepCasket>("cryptosleep"));
            yield return ("mp-ancient-cryptosleep-eject", run => run.EjectFixture<Building_AncientCryptosleepCasket>("ancient-cryptosleep"));
            yield return ("mp-crate-eject", run => run.EjectFixture<Building_Crate>("crate"));
            yield return ("mp-genebank-drop-contained", run => run.GenebankDrop());
            yield return ("mp-transporter-unload-contained", run => run.TransporterDropLoaded());
            yield return ("mp-transporter-edit-load-and-cancel", run => run.TransporterEditLoad());
            yield return ("mp-cancel-reinstall-blueprint", run => run.CancelReinstallBlueprint());

            foreach (var scenario in CaravanActionCases())
                yield return scenario;
        }

        private Thing CargoFixture(string key) => OrderFixture("mp-cargo-" + key);

        private IEnumerable<Thing> ActiveCargoFixtures() => fixtures.ExtraFixtures
            .Where(pair => pair.Key.StartsWith("mp-cargo-", StringComparison.Ordinal) && !pair.Value.Destroyed)
            .Select(pair => pair.Value);

        private Prepared EjectFixture<T>(string key) where T : Building_Casket
        {
            if (CargoFixture(key) is not T { Spawned: true } container || CargoFixture(key + "-payload") is not { } payload ||
                !container.GetDirectlyHeldThings().Contains(payload))
                return Prepared.Skip("no-ejection-fixture:" + key);
            var eject = Command(typeof(T), nameof(Building_Casket.EjectContents));
            if (container is Building_CryptosleepCasket)
            {
                var cell = container.Position;
                var recentFilth = cell.GetThingList(map).Where(thing => thing.def == ThingDefOf.Filth_Slime).ToHashSet();
                IEnumerable<Thing> FixtureFilth() => cell.GetThingList(map)
                    .Where(thing => thing.def == ThingDefOf.Filth_Slime && !recentFilth.Contains(thing));
                colonyCleanup.Add((() => FixtureFilth().Any(), () =>
                {
                    foreach (var filth in FixtureFilth().ToArray()) filth.Destroy(DestroyMode.Vanish);
                }));
            }
            var step = InvokeStep(1, container, eject, () => Array.Empty<object>(),
                () => (payload.Spawned && payload.Map == map && container.GetDirectlyHeldThings().Count == 0).ToString(), "True")
                with { Details = () => $"payload={payload.thingIDNumber}@{payload.Position.x},{payload.Position.z}" };
            return new Prepared(new Queue<Step>(new[] { step }), container.thingIDNumber);
        }

        private Prepared GenebankDrop()
        {
            var bank = CargoFixture("gene-bank");
            if (bank?.TryGetComp<CompGenepackContainer>() is not { } container || CargoFixture("gene-pack") is not Genepack pack ||
                !container.GetDirectlyHeldThings().Contains(pack))
                return Prepared.Skip("no-gene-bank-drop-fixture");
            return PrepareContentsDrop(bank, pack, new ITab_ContentsGenepackHolder(), typeof(ITab_ContentsBase));
        }

        private Prepared TransporterDropLoaded()
        {
            var parent = CargoFixture("pod");
            if (parent?.TryGetComp<CompTransporter>() is not { } pod || CargoFixture("pod-held") is not { } item ||
                !pod.GetDirectlyHeldThings().Contains(item))
                return Prepared.Skip("no-loaded-transporter-fixture");
            return PrepareContentsDrop(parent, item, new ITab_ContentsTransporter(), typeof(ITab_ContentsTransporter));
        }

        private Prepared PrepareContentsDrop(Thing parent, Thing item, ITab_ContentsBase tab, Type commandOwner)
        {
            var drop = Command(commandOwner, "OnDropThing");
            var contents = item.holdingOwner;
            var original = contents.Where(thing => thing != item).ToHashSet();
            var step = new Step(players[0], null, drop,
                () => () => UsingSelection(parent, () => drop.Invoke(tab, new object[] { item, item.stackCount })),
                () => (item.Spawned && item.Map == map && !contents.Contains(item) && original.SetEquals(contents)).ToString(),
                "True", Details: () => $"dropped={item.thingIDNumber}@{item.Position.x},{item.Position.z}",
                TargetMatches: target => target?.GetType() == tab.GetType());
            return new Prepared(new Queue<Step>(new[] { step }), parent.thingIDNumber);
        }

        private Prepared TransporterEditLoad()
        {
            var parent = CargoFixture("pod");
            if (parent?.TryGetComp<CompTransporter>() is not { } pod || CargoFixture("pod-stock") is not { Spawned: true } stock ||
                pod.LoadingInProgressOrReadyToLaunch)
                return Prepared.Skip("no-idle-transporter-and-stock");
            var manager = map.MpComp().sessionManager;
            TransporterLoading Current() => manager.AllSessions.OfType<TransporterLoading>()
                .FirstOrDefault(session => session.transporters.Contains(pod));
            TransporterLoading opened = null;
            TransferableOneWay Pending() => pod.leftToLoad?.SingleOrDefault(item => item.things.Contains(stock));
            colonyCleanup.Add((() => Current() != null || pod.LoadingInProgressOrReadyToLaunch, () =>
            {
                if (Current() is { } session) manager.RemoveSession(session);
                if (pod.LoadingInProgressOrReadyToLaunch) pod.CancelLoad();
            }));
            var open = Command(typeof(Command_LoadToTransporter), nameof(Command_LoadToTransporter.ProcessInput));
            var tab = new ITab_ContentsTransporter();
            var reduce = Command(typeof(ITab_ContentsTransporter), "OnDropToLoadThing");
            var cancel = AccessTools.DeclaredMethod(typeof(CompTransporter), nameof(CompTransporter.CancelLoad), Type.EmptyTypes);
            RequireRegistration(cancel);
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, open, () => () =>
                    new Command_LoadToTransporter { transComp = pod }.ProcessInput(new Event { type = EventType.MouseDown }), () =>
                    {
                        opened = Current();
                        return (stock.IsInAnyStorage() && opened != null && opened.transporters.SequenceEqual(new[] { pod }) &&
                            opened.GetTransferableByThingId(stock.thingIDNumber) != null).ToString();
                    }, "True", Details: () => $"session={opened != null}|pods={opened?.transporters.Count}|stock={stock.thingIDNumber}|stored={stock.IsInAnyStorage()}",
                    TargetMatches: target => target is Command_LoadToTransporter command && command.transComp == pod),
                TransferSelection(0, () => opened, () => opened.GetTransferableByThingId(stock.thingIDNumber), 3),
                SessionEdit(1, Command(typeof(TransporterLoading), nameof(TransporterLoading.TryAccept)), () => opened,
                    () => (Current() == null && pod.LoadingInProgressOrReadyToLaunch && Pending()?.CountToTransfer == 3).ToString(), "True"),
                new Step(players[0], null, reduce,
                    () => () => UsingSelection(parent, () => reduce.Invoke(tab, new object[] { Pending(), 1 })),
                    () => (Pending()?.CountToTransfer == 2 && stock.Spawned && stock.stackCount == 4).ToString(), "True",
                    TargetMatches: target => target is ITab_ContentsTransporter),
                InvokeStep(1, pod, cancel, () => Array.Empty<object>(),
                    () => (Current() == null && !pod.LoadingInProgressOrReadyToLaunch && pod.leftToLoad.NullOrEmpty() &&
                        stock.Spawned && stock.stackCount == 4).ToString(), "True"),
            }), parent.thingIDNumber);
        }

        private Prepared CancelReinstallBlueprint()
        {
            if (CargoFixture("reinstall-source") is not Building { Spawned: true } building ||
                CargoFixture("reinstall-blueprint") is not Blueprint_Install { Spawned: true } blueprint ||
                InstallBlueprintUtility.ExistingBlueprintFor(building) != blueprint)
                return Prepared.Skip("no-dedicated-reinstall-blueprint");
            var position = building.Position;
            var cancel = Command(typeof(InstallBlueprintUtility), nameof(InstallBlueprintUtility.CancelBlueprintsFor));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, cancel, () => new object[] { building },
                    () => (blueprint.Destroyed && InstallBlueprintUtility.ExistingBlueprintFor(building) == null &&
                        building.Spawned && building.Map == map && building.Position == position).ToString(), "True"),
            }), building.thingIDNumber);
        }
    }
}
