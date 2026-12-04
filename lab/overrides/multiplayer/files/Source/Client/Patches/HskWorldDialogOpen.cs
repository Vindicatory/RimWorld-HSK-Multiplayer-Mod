using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Window), nameof(Window.PreOpen))]
internal static class HskWorldDialogOpen
{
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.ToList();
        var selector = AccessTools.PropertyGetter(typeof(Find), nameof(Find.WorldSelector));
        var notify = AccessTools.Method(typeof(WorldSelector), nameof(WorldSelector.Notify_DialogOpened));
        for (int index = 0; index + 1 < body.Count; index++)
        {
            if (!body[index].Calls(selector) || !body[index + 1].Calls(notify))
                continue;
            body[index].opcode = OpCodes.Nop;
            body[index].operand = null;
            body[index + 1].opcode = OpCodes.Call;
            body[index + 1].operand = AccessTools.DeclaredMethod(typeof(HskWorldDialogOpen), nameof(NotifyWhenReady));
        }
        return body;
    }

    private static void NotifyWhenReady() => Find.World?.UI?.selector?.Notify_DialogOpened();
}
