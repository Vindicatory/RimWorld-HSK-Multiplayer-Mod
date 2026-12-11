using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCoreDeferredOutputs
{
    static bool Prepare() => Enumerable.Any(TargetMethods());

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var (typeName, tick) in new[] { ("SK.Building_Composter", "TickRare"), ("SK.Events.Ticker_ORcounter", "Tick") })
            if (AccessTools.TypeByName(typeName) is { } type && AccessTools.DeclaredMethod(type, tick) is { } method)
                yield return method;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var create = AccessTools.DeclaredMethod(typeof(ThingMaker), nameof(ThingMaker.MakeThing),
            new[] { typeof(ThingDef), typeof(ThingDef) });
        var spawn = AccessTools.DeclaredMethod(typeof(GenSpawn), nameof(GenSpawn.Spawn),
            new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(WipeMode) });
        var body = instructions.ToList();
        var expectedDef = __originalMethod.Name == "TickRare" ? "Compost" : "ShipWreck";
        int[] allocations = Enumerable.Range(2, System.Math.Max(0, body.Count - 2)).Where(index =>
            body[index].Calls(create) && body[index - 2].operand is FieldInfo field && field.Name == expectedDef).ToArray();
        if (allocations.Length != 1 || !Enumerable.Any(body, instruction => instruction.Calls(spawn)))
            return body;

        body[allocations[0]].operand = AccessTools.DeclaredMethod(typeof(HskCoreDeferredOutputs), nameof(Defer));
        var commit = AccessTools.DeclaredMethod(typeof(HskCoreDeferredOutputs), nameof(Spawn));
        foreach (var instruction in body)
            if (instruction.Calls(spawn))
                instruction.operand = commit;
        return body;
    }

    // These routines only set the pending object's stack count before deciding whether to spawn it.
    private sealed class PendingOutput : ThingWithComps
    {
        internal ThingDef StuffDef;
    }

    private static Thing Defer(ThingDef def, ThingDef stuff) => Multiplayer.Client != null || Multiplayer.reloading
        ? new PendingOutput { def = def, StuffDef = stuff, stackCount = 1 }
        : ThingMaker.MakeThing(def, stuff);

    private static Thing Spawn(Thing thing, IntVec3 cell, Map map, WipeMode wipeMode)
    {
        if (thing is PendingOutput pending)
        {
            thing = ThingMaker.MakeThing(pending.def, pending.StuffDef);
            thing.stackCount = pending.stackCount;
        }
        return GenSpawn.Spawn(thing, cell, map, wipeMode);
    }
}
