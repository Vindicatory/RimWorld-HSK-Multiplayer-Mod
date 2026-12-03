using System.Reflection;
using HarmonyLib;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCorrectIngredientsPatch
{
    static bool Prepare() => TargetMethod() != null;

    static MethodBase TargetMethod()
    {
        var patch = AccessTools.TypeByName("AssortedTweaks.CorrectIngredients");
        return patch != null ? AccessTools.DeclaredMethod(patch, "Postfix") : null;
    }

    // This optional spawn hook uses Unity's local RNG and rewrites ingredients with transient defs.
    static bool Prefix() => Multiplayer.Client == null && !Multiplayer.reloading;
}
