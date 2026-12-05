using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeShieldOwner
{
    private static readonly Type cePatch = AccessTools.TypeByName("CombatExtended.HarmonyCE.CompShield_PatchCheckPreAbsorbDamage");
    private static readonly MethodInfo owner = AccessTools.PropertyGetter(typeof(CompShield), "PawnOwner");
    private static readonly Func<CompShield, Pawn> getOwner =
        (Func<CompShield, Pawn>)owner?.CreateDelegate(typeof(Func<CompShield, Pawn>));

    static bool Prepare() => getOwner != null && TargetMethod() != null;
    static MethodBase TargetMethod() => cePatch == null ? null : AccessTools.DeclaredMethod(cePatch, "Prefix");

    static bool Prefix(ref bool __result, ref bool __0, CompShield __2)
    {
        if (getOwner(__2) != null)
            return true;

        // Route unworn shields through the vanilla owner check before CE spends energy or starts break effects.
        __0 = false;
        __result = true;
        return false;
    }
}
