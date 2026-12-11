using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCeLaserBeam
{
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    [HarmonyPatch]
    internal static class Placement
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.Lasers.LaserBeamCE") is { } type
            ? AccessTools.DeclaredMethod(type, "SpawnBeam") : null;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var camera = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CameraDriver));
            var view = AccessTools.PropertyGetter(typeof(CameraDriver), nameof(CameraDriver.CurrentViewRect));
            var replacement = AccessTools.DeclaredMethod(typeof(Placement), nameof(PlacementRect));
            var body = instructions.ToList();
            for (int i = 0; i < body.Count; i++)
            {
                var instruction = body[i];
                if (instruction.Calls(camera) && i + 1 < body.Count && body[i + 1].Calls(view))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    var getter = body[++i];
                    getter.opcode = OpCodes.Call;
                    getter.operand = replacement;
                    yield return getter;
                }
                else
                    yield return instruction;
            }
        }

        private static CellRect PlacementRect(Thing beam) => Shared
            ? CellRect.WholeMap(beam.Map)
            : Find.CameraDriver.CurrentViewRect;
    }

    [HarmonyPatch]
    internal static class Checkpoint
    {
        static bool Prepare() => TargetMethod() != null;

        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.Lasers.LaserBeamGraphicCE") is { } type
            ? AccessTools.DeclaredMethod(type, nameof(Thing.ExposeData)) : null;

        static void Postfix(ref int ___ticksToDetonation, ref Thing ___launcher, ref ThingDef ___equipmentDef)
        {
            if (!Shared)
                return;

            Scribe_Values.Look(ref ___ticksToDetonation, "hskCeLaserDetonationTicks", 0);
            Scribe_References.Look(ref ___launcher, "hskCeLaserLauncher");
            Scribe_Defs.Look(ref ___equipmentDef, "hskCeLaserEquipmentDef");
        }
    }
}
