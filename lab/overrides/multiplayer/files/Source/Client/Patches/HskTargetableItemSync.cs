using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(CompTargetable), nameof(CompTargetable.OrderForceTarget))]
internal static class HskTargetableItemSync
{
    private static readonly AccessTools.FieldRef<CompTargetable, Pawn> casterRef =
        AccessTools.FieldRefAccess<CompTargetable, Pawn>("caster");

    private static bool Prefix(CompTargetable __instance, LocalTargetInfo target)
    {
        if (!Multiplayer.ShouldSync) return true;
        var caster = __instance.CasterPawn;
        casterRef(__instance) = null;
        if (caster != null && target.HasThing)
            Commit(__instance, caster, target);
        return false;
    }

    [SyncMethod]
    internal static void Commit(CompTargetable component, Pawn caster, LocalTargetInfo target)
    {
        if (component?.parent is not { Destroyed: false } item || caster is not { Spawned: true, Dead: false } ||
            caster.Map != item.MapHeld || target.Thing is not { Spawned: true } thing || thing.Map != caster.Map ||
            !component.ValidateTarget(target, showMessages: false)) return;

        HskTargetingReplay.WithCaster(ref casterRef(component), caster, () => component.OrderForceTarget(target));
    }
}
