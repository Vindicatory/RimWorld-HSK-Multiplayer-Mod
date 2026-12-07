using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> TargetableItemCases()
        {
            yield return ("mp-target-item-client-first-corpse", run => run.TargetableItem(1, "a"));
            yield return ("mp-target-item-client-second-corpse", run => run.TargetableItem(1, "b"));
            yield return ("mp-target-item-host-first-corpse", run => run.TargetableItem(0, "a"));
            yield return ("mp-target-item-host-second-corpse", run => run.TargetableItem(0, "b"));
            yield return ("mp-target-item-client-reject-pawn", run => run.TargetableItem(1, null));
            yield return ("mp-target-item-host-reject-pawn", run => run.TargetableItem(0, null));
        }

        private Prepared TargetableItem(int peer, string corpseKey)
        {
            if (PawnOrderFixture("targetable-serum") is not { Spawned: true } item ||
                item.TryGetComp<CompTargetable>() is not { } component || item.TryGetComp<CompUsable>() is not { } usable ||
                PawnOrderFixture("worker") is not Pawn { Spawned: true } hostPawn ||
                PawnOrderFixture("targetable-caster") is not Pawn { Spawned: true } clientPawn)
                return Prepared.Skip("no-targetable-item-and-two-casters");
            var caster = peer == 0 ? hostPawn : clientPawn;
            var other = peer == 0 ? clientPawn : hostPawn;
            var target = new LocalTargetInfo(corpseKey == null ? other : PawnOrderFixture("targetable-corpse-" + corpseKey));
            bool expected = corpseKey != null;
            if (!target.HasThing || component.ValidateTarget(target, showMessages: false) != expected)
                return Prepared.Skip("no-matching-item-target-fixture");
            var commit = Command(typeof(HskTargetableItemSync), nameof(HskTargetableItemSync.Commit));
            bool UsingItem(Pawn pawn) => pawn.jobs.AllJobs().Any(job => job.def == usable.Props.useJob && job.targetA.Thing == item);
            return MenuJobCase(caster, new Step(players[peer], null, commit, () => () => UsingSelection(caster, () =>
            {
                if (!component.SelectedUseOption(caster))
                    throw new InvalidOperationException("The fixture item did not open the native targeter.");
                try { component.OrderForceTarget(target); }
                finally { Find.Targeter.StopTargeting(); }
            }), () => (!UsingItem(other) && (expected
                ? caster.jobs.AllJobs().Any(job => job.def == usable.Props.useJob && job.targetA.Thing == item && job.targetB == target)
                : !UsingItem(caster))).ToString(), "True"));
        }
    }
}
