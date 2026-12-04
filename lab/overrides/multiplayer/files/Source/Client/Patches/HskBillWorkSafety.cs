using System.Collections.Generic;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Toils_Recipe), nameof(Toils_Recipe.MakeUnfinishedThingIfNeeded))]
internal static class HskBillWorkSafety
{
    static void Postfix(Toil __result)
    {
        var start = __result.initAction;
        __result.initAction = () =>
        {
            if (Multiplayer.Client == null && !Multiplayer.reloading)
            {
                start();
                return;
            }

            var jobs = __result.actor?.jobs;
            var job = jobs?.curJob;
            if (job == null)
                return;

            var recipe = job.RecipeDef;
            if (recipe?.unfinishedThingDef is { MadeFromStuff: true } &&
                job.GetTarget(TargetIndex.B).Thing is not UnfinishedThing &&
                !HasUsableStuff(job.placedThings, recipe.productHasIngredientStuff))
            {
                // The vanilla toil splits and despawns ingredients before it dereferences the dominant one.
                jobs.EndCurrentJob(JobCondition.Incompletable);
                return;
            }

            start();
        };
    }

    private static bool HasUsableStuff(List<ThingCountClass> placed, bool usesFirstIngredient)
    {
        if (placed == null)
            return false;

        bool hasStuff = false;
        bool first = true;
        foreach (var entry in placed)
        {
            if (entry == null || (entry.Count > 0 && entry.thing is not { Destroyed: false, stackCount: > 0 }))
                return false;
            if (entry.Count <= 0)
                continue;

            if (!usesFirstIngredient || first)
                hasStuff |= entry.thing.def.IsStuff;
            first = false;
        }
        return hasStuff;
    }
}
