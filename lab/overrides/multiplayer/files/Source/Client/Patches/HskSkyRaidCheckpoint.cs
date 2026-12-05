using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client.Patches;

internal static class HskSkyRaidCheckpoint
{
    private static readonly Type Component = AccessTools.TypeByName("SkyMind.MapComponent_SkyAI");
    private static readonly ConditionalWeakTable<MapComponent, Saved> Pending = new();

    private sealed class Saved
    {
        public Dictionary<Pawn, string> Tokens;
        public List<string> Values;
        public Dictionary<Pawn, LordToil> Destination;
    }

    [HarmonyPatch]
    internal static class Expose
    {
        static bool Prepare() => Component != null;
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Component, "ExposeData");
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                if (op.operand is MethodInfo m && m.DeclaringType == typeof(Scribe_Collections) &&
                    m.Name == "Look" && m.IsGenericMethod && m.GetGenericArguments().SequenceEqual(new[] { typeof(Pawn), typeof(LordToil) }))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Expose), nameof(Look)));
                }
                else yield return op;
            }
        }

        private static void Look(ref Dictionary<Pawn, LordToil> toils, string label, LookMode keyMode, LookMode valueMode,
            ref List<Pawn> keys, ref List<LordToil> values, bool logNullErrors, bool destroyedKeys, bool destroyedValues, MapComponent component)
        {
            var saved = Pending.GetValue(component, _ => new Saved());
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                saved.Tokens = new Dictionary<Pawn, string>();
                foreach (var pair in toils)
                {
                    var lord = pair.Value?.lord;
                    int index = lord?.Graph?.lordToils.IndexOf(pair.Value) ?? -1;
                    if (index >= 0) saved.Tokens[pair.Key] = SkyRaidToilReference.Encode(lord.loadID, index);
                }
            }
            Scribe_Collections.Look(ref saved.Tokens, label, keyMode, LookMode.Value, ref keys, ref saved.Values,
                logNullErrors, destroyedKeys, destroyedValues);
            if (Scribe.mode == LoadSaveMode.Saving) Pending.Remove(component);
            else saved.Destination = toils ??= new Dictionary<Pawn, LordToil>();
        }
    }

    [HarmonyPatch]
    internal static class FinalizeMap
    {
        static bool Prepare() => Component != null;
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Component, "FinalizeInit");
        static void Prefix(MapComponent __instance)
        {
            if (!Pending.TryGetValue(__instance, out var saved)) return;
            Pending.Remove(__instance);
            if (saved.Tokens == null) return;
            foreach (var pair in saved.Tokens)
            {
                if (pair.Key == null) continue;
                var toil = SkyRaidToilReference.Resolve(pair.Value,
                    id => __instance.map.lordManager.lords.FirstOrDefault(lord => lord.loadID == id)?.Graph?.lordToils,
                    pair.Key.GetLord()?.Graph?.lordToils);
                if (toil != null) saved.Destination[pair.Key] = toil;
            }
        }
    }

    [HarmonyPatch]
    internal static class Squad
    {
        private static readonly Type Type = AccessTools.TypeByName("SkyMind.SquadData");
        static bool Prepare() => Type != null;
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Type, "ExposeData");
        static void Postfix(ref List<Pawn> ___squadPawns, ref List<Thing> ___buildingAttackList)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            (___squadPawns ??= new List<Pawn>()).RemoveAll(pawn => pawn == null);
            (___buildingAttackList ??= new List<Thing>()).RemoveAll(thing => thing == null);
        }
    }
}
