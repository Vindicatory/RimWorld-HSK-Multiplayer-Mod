using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskSimulationLocations
{
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch]
    internal static class CounterRaid
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() =>
            AccessTools.TypeByName("CombatExtended.WorldObjects.HostilityRaider") is { } type
                ? AccessTools.DeclaredMethod(type, "TryRaid", new[] { typeof(Map), typeof(float) })
                : null;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var current = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));
            var resolve = AccessTools.DeclaredMethod(typeof(CounterRaid), nameof(Resolve));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(current))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.operand = resolve;
                }
                yield return instruction;
            }
        }

        private static Map Resolve(Map target) => Shared ? target : Find.CurrentMap;
    }

    [HarmonyPatch]
    internal static class WearableLight
    {
        static bool Prepare() => Enumerable.Any(TargetMethods());
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "SK.ApparelWithMiningLight", "SK.Apparel_PowerArmorShield" })
                if (AccessTools.TypeByName(name) is { } type && AccessTools.DeclaredMethod(type, "SwitchOnLight") is { } method)
                    yield return method;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var draw = AccessTools.PropertyGetter(typeof(Thing), nameof(Thing.DrawPos));
            var cell = AccessTools.DeclaredMethod(typeof(WearableLight), nameof(Cell));
            var body = instructions.ToList();
            for (int i = 1; i < body.Count; i++)
            {
                if (!body[i - 1].Calls(draw) || body[i].operand is not MethodInfo conversion ||
                    conversion.DeclaringType != typeof(IntVec3Utility) || conversion.Name != "ToIntVec3")
                    continue;

                body[i - 1].opcode = OpCodes.Nop;
                body[i - 1].operand = null;
                body[i].operand = cell;
            }
            return body;
        }

        private static IntVec3 Cell(Thing wearer) => Shared ? wearer.Position : wearer.DrawPos.ToIntVec3();
    }
}
