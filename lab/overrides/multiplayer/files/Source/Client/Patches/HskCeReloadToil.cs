using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeReloadToil
{
    private static readonly Type Driver = AccessTools.TypeByName("CombatExtended.JobDriver_ReloadTurret");
    private static readonly MethodInfo MoveNext = Driver == null ? null :
        AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(Driver, "MakeNewToils"));

    static bool Prepare() => MoveNext != null;
    static MethodBase TargetMethod() => MoveNext;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
    {
        var instructions = code.ToList();
        if (!HskCeReloadPath.Rewrite(instructions, AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.InteractionCell)),
                AccessTools.Method(typeof(Toils_Goto), nameof(Toils_Goto.GotoCell), new[] { typeof(IntVec3), typeof(PathEndMode) }),
                AccessTools.DeclaredMethod(typeof(HskCeReloadToil), nameof(DeferredGoto))))
            Log.Error("HSK Multiplayer could not defer the Combat Extended turret reload interaction cell.");
        return instructions;
    }

    private static Toil DeferredGoto(Thing turret, PathEndMode mode) => turret?.Map != null && Multiplayer.Client == null
        ? Toils_Goto.GotoCell(turret.InteractionCell, mode)
        : Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
}
