using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeArtilleryPatch
{
    private static readonly MethodInfo tryAttack = FindAttackMethod();

    static bool Prepare() => tryAttack != null;
    static MethodBase TargetMethod() => tryAttack;

    static bool Prefix(Thing __instance, GlobalTargetInfo __0, LocalTargetInfo __1, ref bool __result) =>
        HskCeUiCommit.SendAttack(Multiplayer.ShouldSync, __0.IsValid,
            () => OrderWorldAttack(__instance, __0, __1), ref __result);

    [SyncMethod]
    private static void OrderWorldAttack(Thing turret, GlobalTargetInfo target, LocalTargetInfo localTarget)
    {
        if (turret?.Spawned == true && tryAttack?.DeclaringType.IsInstanceOfType(turret) == true)
            tryAttack.Invoke(turret, new object[] { target, localTarget });
    }

    private static MethodInfo FindAttackMethod()
    {
        var turret = AccessTools.TypeByName("CombatExtended.Building_TurretGunCE");
        return turret == null ? null : AccessTools.DeclaredMethod(turret, "TryAttackWorldTarget",
            new[] { typeof(GlobalTargetInfo), typeof(LocalTargetInfo) });
    }
}
