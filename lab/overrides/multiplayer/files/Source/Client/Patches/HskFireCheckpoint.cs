using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskFireCheckpoint
{
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch(typeof(Fire), nameof(Fire.ExposeData))]
    internal static class Timers
    {
        static void Postfix(ref int ___ticksSinceSpread, ref int ___ticksUntilSmoke)
        {
            if (!Shared) return;
            Scribe_Values.Look(ref ___ticksSinceSpread, "hskMpTicksSinceSpread", 0);
            Scribe_Values.Look(ref ___ticksUntilSmoke, "hskMpTicksUntilSmoke", 0);
        }
    }

    [HarmonyPatch(typeof(Fire), nameof(Fire.SpawnSetup))]
    internal static class Spawn
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var body = instructions.ToList();
            var spread = AccessTools.PropertyGetter(typeof(Fire), "SpreadInterval");
            var field = AccessTools.Field(typeof(Fire), "ticksSinceSpread");
            int i = body.FindIndex(op => op.Calls(spread));
            if (i < 2 || i + 5 >= body.Count || body[i - 2].opcode != OpCodes.Ldarg_0 ||
                body[i - 1].opcode != OpCodes.Ldarg_0 || !body[i + 1].Calls(AccessTools.PropertyGetter(typeof(Rand), "Value")) ||
                body[i + 2].opcode != OpCodes.Mul || body[i + 3].opcode != OpCodes.Conv_I4 || !body[i + 4].StoresField(field))
                throw new InvalidOperationException("Unrecognized fire spread initialization.");
            var resume = generator.DefineLabel();
            body[i + 5].labels.Add(resume);
            var guard = new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(body[i - 2]);
            body.InsertRange(i - 2, new[] { guard,
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Spawn), nameof(Resume))),
                new CodeInstruction(OpCodes.Brtrue, resume) });
            return body;
        }

        private static bool Resume(bool respawningAfterLoad) => respawningAfterLoad && Shared;
    }
}
