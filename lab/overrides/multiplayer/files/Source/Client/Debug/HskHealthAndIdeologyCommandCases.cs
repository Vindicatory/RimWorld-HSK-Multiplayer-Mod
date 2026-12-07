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
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> HealthAndIdeologyCommandCases()
        {
            yield return ("mp-prisoner-conversion-ideology", run => run.PrisonerConversionIdeology());
            yield return ("mp-slave-cancel-execution", run => run.CancelSlaveExecution());
            yield return ("mp-death-refusal-use", run => run.TriggerDeathRefusal());
        }

        private static object CallbackTarget(Type type, params (string Name, object Value)[] fields)
        {
            var target = Activator.CreateInstance(type, nonPublic: true);
            foreach (var (name, value) in fields)
            {
                var field = AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
                field.SetValue(target, value);
            }
            return target;
        }

        private Step CapturedCallback(int peer, Thing owner, MethodInfo entry, Func<object> create, Func<bool> changed) =>
            new(players[peer], null, entry, () => () => UsingSelection(owner, () => entry.Invoke(create(), Array.Empty<object>())),
                () => changed().ToString(), "True", TargetMatches: target => target?.GetType() == entry.DeclaringType);

        private Prepared EjectAssemblerGenepack()
        {
            if (DeviceFixture("assembler") is not Building_GeneAssembler { Working: false } assembler ||
                DeviceFixture("bank-pack") is not Genepack keep || DeviceFixture("bank-menu-pack") is not Genepack eject ||
                assembler.GetGeneBankHoldingPack(eject) is not { } bank || !bank.GetDirectlyHeldThings().Contains(keep))
                return Prepared.Skip("no-two-genepacks-in-linked-bank");
            var entry = RegisteredLambda(typeof(Dialog_CreateXenogerm), "DrawGenepack", 8);
            return SingleDeviceStep(assembler, CapturedCallback(1, assembler, entry,
                () => CallbackTarget(entry.DeclaringType, ("<>4__this", new Dialog_CreateXenogerm(assembler)), ("genepack", eject)),
                () => eject.Spawned && eject.Map == map && !bank.GetDirectlyHeldThings().Contains(eject) &&
                    bank.GetDirectlyHeldThings().Contains(keep)));
        }

        private Prepared PrisonerConversionIdeology()
        {
            if (DeviceFixture("conversion-prisoner") is not Pawn { Spawned: true, IsPrisonerOfColony: true } prisoner ||
                Faction.OfPlayer.ideos?.PrimaryIdeo is not { } targetIdeo || prisoner.guest.ideoForConversion == targetIdeo ||
                !map.mapPawns.FreeColonistsSpawned.Any(pawn => pawn.Ideo == targetIdeo && !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Warden)))
                return Prepared.Skip("no-prisoner-and-warden-of-target-ideology");
            var entry = RegisteredLambda(typeof(ITab_Pawn_Visitor), "DoPrisonerTab", 5);
            var outer = AccessTools.Field(entry.DeclaringType, "CS$<>8__locals1");
            object Closure() => CallbackTarget(entry.DeclaringType, ("newIdeo", targetIdeo), (outer.Name,
                CallbackTarget(outer.FieldType, ("<>4__this", new ITab_Pawn_Prisoner()), ("wildMan", false))));
            var assignedIdeo = prisoner.Ideo;
            return SingleDeviceStep(prisoner, CapturedCallback(1, prisoner, entry, Closure,
                () => prisoner.IsPrisonerOfColony && prisoner.Ideo == assignedIdeo && prisoner.guest.ideoForConversion == targetIdeo));
        }

        private Prepared CancelSlaveExecution()
        {
            if (DeviceFixture("execution-cancel-slave") is not Pawn { Spawned: true, IsSlaveOfColony: true } pawn ||
                pawn.guest.slaveInteractionMode != SlaveInteractionModeDefOf.Execute)
                return Prepared.Skip("no-slave-with-pending-execution-selection");
            var entry = RegisteredLambda(typeof(ITab_Pawn_Visitor), "DoSlaveTab", 6);
            var restore = SlaveInteractionModeDefOf.NoInteraction;
            return SingleDeviceStep(pawn, CapturedCallback(0, pawn, entry,
                () => CallbackTarget(entry.DeclaringType, ("<>4__this", new ITab_Pawn_Slave()), ("currentSlaveIteractionMode", restore)),
                () => pawn.IsSlaveOfColony && pawn.guest.slaveInteractionMode == restore));
        }

        private Prepared TriggerDeathRefusal()
        {
            if (DeviceFixture("death-refusal-corpse") is not Corpse { Spawned: true, InnerPawn: { Dead: true } pawn } corpse ||
                pawn.health.hediffSet.hediffs.OfType<Hediff_DeathRefusal>().SingleOrDefault() is not { UsesLeft: > 0 } refusal)
                return Prepared.Skip("no-corpse-with-death-refusal");
            var entry = RegisteredLambda(typeof(Hediff_DeathRefusal), nameof(Hediff_DeathRefusal.GetGizmos), 2);
            var uses = refusal.UsesLeft;
            return SingleDeviceStep(corpse, new Step(players[1], null, entry, () => () => UsingSelection(corpse, () =>
                refusal.GetGizmos().OfType<Command_Action>().Single(command => !command.Disabled && command.action?.Method == entry).action()),
                () => (pawn.Dead && refusal.resurrecting && refusal.UsesLeft == uses - 1 && !refusal.resurrectTimer.Finished).ToString(), "True",
                TargetMatches: target => target?.GetType() == entry.DeclaringType));
        }
    }
}
