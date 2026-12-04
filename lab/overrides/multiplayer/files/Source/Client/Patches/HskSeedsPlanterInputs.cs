using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskSeedsPlanterInputs
{
    private static readonly FieldInfo jobTarget = AccessTools.Field(typeof(Job), nameof(Job.targetB));
    private static readonly MethodInfo targetThing = AccessTools.PropertyGetter(typeof(LocalTargetInfo), nameof(LocalTargetInfo.Thing));
    private static readonly FieldInfo thingDef = AccessTools.Field(typeof(Thing), nameof(Thing.def));
    private static readonly MethodInfo contains = AccessTools.Method(typeof(string), nameof(string.Contains), new[] { typeof(string) });

    static bool Prepare() => TargetMethod() != null;
    static MethodBase TargetMethod() =>
        AccessTools.TypeByName("SeedsPlease.WorkGiver_GrowerSowWithSeeds") is { } worker
            ? AccessTools.DeclaredMethod(worker, "JobOnCell", new[] { typeof(Pawn), typeof(IntVec3), typeof(bool) })
            : null;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        for (int i = 1; i < codes.Count; i++)
        {
            if (codes[i].Calls(contains) && codes[i - 1].opcode == OpCodes.Ldstr &&
                codes[i - 1].operand is "Fungiponics" or "Hydroponic")
            {
                codes[i].opcode = OpCodes.Call;
                codes[i].operand = AccessTools.DeclaredMethod(typeof(HskSeedsPlanterInputs), nameof(HasTag));
            }
            if (i + 2 < codes.Count && codes[i].LoadsField(jobTarget, byAddress: true) &&
                codes[i + 1].Calls(targetThing) && codes[i + 2].LoadsField(thingDef))
            {
                // The base sow job can have no target B. Its plant def already identifies the seed item.
                codes[i].opcode = OpCodes.Call;
                codes[i].operand = AccessTools.DeclaredMethod(typeof(HskSeedsPlanterInputs), nameof(SeedFor));
                codes[i + 1].opcode = codes[i + 2].opcode = OpCodes.Nop;
                codes[i + 1].operand = codes[i + 2].operand = null;
            }
        }
        return codes;
    }

    private static bool HasTag(string tag, string value) => tag?.Contains(value) == true;
    private static ThingDef SeedFor(Job job) => job.plantDefToSow?.blueprintDef;
}
