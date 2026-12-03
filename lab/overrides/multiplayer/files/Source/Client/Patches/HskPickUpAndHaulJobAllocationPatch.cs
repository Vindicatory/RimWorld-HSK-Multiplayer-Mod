using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskPickUpAndHaulJobAllocationPatch
{
    private static readonly MethodInfo checkUnload = FindUnloadCheck();
    private static readonly MethodInfo makeJob = AccessTools.Method(typeof(JobMaker), nameof(JobMaker.MakeJob),
        new[] { typeof(JobDef), typeof(LocalTargetInfo) });

    private static MethodInfo FindUnloadCheck()
    {
        var type = AccessTools.TypeByName("PickUpAndHaul.PawnUnloadChecker");
        return type != null
            ? AccessTools.DeclaredMethod(type, "CheckIfPawnShouldUnloadInventory", new[] { typeof(Pawn), typeof(bool) })
            : null;
    }

    static bool Prepare() => checkUnload != null;
    static MethodBase TargetMethod() => checkUnload;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.ToList();
        if (body.Count < 5 || body[0].opcode != OpCodes.Ldsfld
            || body[0].operand is not FieldInfo { Name: "UnloadYourHauledInventory" } jobDef
            || body[1].opcode != OpCodes.Ldarg_0 || body[2].opcode != OpCodes.Call
            || body[2].operand is not MethodInfo { Name: "op_Implicit" } toTarget
            || !body[3].Calls(makeJob) || body[4].opcode != OpCodes.Stloc_0
            || Enumerable.Count(body, instruction => instruction.opcode == OpCodes.Stloc_0) != 1
            || !Enumerable.Any(body, instruction => instruction.opcode == OpCodes.Ldloc_0))
        {
            Log.Warning("HSK Lab could not find the expected Pick Up And Haul unload job allocation.");
            return body;
        }

        // Keep the original allocation in solo play. In co-op, initialize the local when it is first used.
        body[3].operand = AccessTools.DeclaredMethod(typeof(HskPickUpAndHaulJobAllocationPatch), nameof(CreateEagerJob));
        var ensure = AccessTools.DeclaredMethod(typeof(HskPickUpAndHaulJobAllocationPatch), nameof(EnsureJob));
        for (int i = body.Count - 1; i > 4; i--)
        {
            if (body[i].opcode != OpCodes.Ldloc_0)
                continue;
            var load = body[i];
            load.opcode = OpCodes.Ldloca_S;
            load.operand = (byte)0;
            body.InsertRange(i + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldsfld, jobDef),
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, toTarget),
                new CodeInstruction(OpCodes.Call, ensure),
            });
        }

        return body;
    }

    private static Job CreateEagerJob(JobDef def, LocalTargetInfo target) =>
        Multiplayer.Client == null && !Multiplayer.reloading ? JobMaker.MakeJob(def, target) : null;

    private static Job EnsureJob(ref Job job, JobDef def, LocalTargetInfo target) =>
        job ??= JobMaker.MakeJob(def, target);
}
