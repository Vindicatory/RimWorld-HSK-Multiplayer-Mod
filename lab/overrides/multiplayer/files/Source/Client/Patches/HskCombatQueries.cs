using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskCombatQueries
{
    [ThreadStatic] internal static Pawn_MeleeVerbs RangedProbe;
    [ThreadStatic] internal static Thing CasingSource;

    [HarmonyPatch(typeof(JobDriver_Wait), nameof(JobDriver_Wait.Notify_StanceChanged))]
    internal static class WaitStance
    {
        // The regular wait toil checks every four ticks. A stance notification can otherwise trigger an extra attack.
        private static bool Prefix() => Multiplayer.Client == null && !Multiplayer.reloading;
    }

    [HarmonyPatch(typeof(JobDriver_Wait), "CheckForAutoAttack")]
    internal static class WaitAttack
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(Pawn), "CurrentEffectiveVerb");
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(getter))
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(WaitAttack), nameof(GetEffective));
                }
                yield return instruction;
            }
        }

        internal static Verb GetEffective(Pawn pawn)
        {
            var previous = RangedProbe;
            try
            {
                RangedProbe = Multiplayer.Client != null ? pawn.meleeVerbs : null;
                return pawn.CurrentEffectiveVerb;
            }
            finally { RangedProbe = previous; }
        }
    }

    [HarmonyPatch(typeof(Pawn_MeleeVerbs), "TryGetMeleeVerb")]
    internal static class MeleeFallback
    {
        static bool Prefix(Pawn_MeleeVerbs __instance) => __instance != RangedProbe;
    }

    [HarmonyPatch]
    internal static class Shot
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            if (AccessTools.TypeByName("CombatExtended.Verb_ShootCE") is not Type type)
                yield break;
            foreach (string name in new[] { "OnCastSuccessful", "ExternalCallDropCasing" })
                if (AccessTools.DeclaredMethod(type, name) is { } method)
                    yield return method;
        }

        static bool Prepare() => AccessTools.TypeByName("CombatExtended.Verb_ShootCE") != null;
        static void Prefix(Verb __instance, out Thing __state)
        {
            __state = CasingSource;
            CasingSource = __instance.Caster;
        }
        static void Finalizer(Thing __state) => CasingSource = __state;
    }

    [HarmonyPatch]
    internal static class CasingFilth
    {
        static MethodBase TargetMethod() => AccessTools.TypeByName("CombatExtended.CE_Utility") is Type type
            ? AccessTools.DeclaredMethod(type, "MakeCasingFilth") : null;
        static bool Prepare() => TargetMethod() != null;
        internal static bool Prefix(ref IntVec3 __0, Map __1)
        {
            if (Multiplayer.Client == null) return true;
            if (Multiplayer.InInterface || CasingSource == null || !CasingSource.Spawned || CasingSource.Map != __1) return false;
            __0 = CasingSource.Position;
            return true;
        }
    }
}
