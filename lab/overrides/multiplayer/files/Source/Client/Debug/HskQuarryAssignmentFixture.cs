using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private const string QuarryFixtureDef = "QRY_MiniQuarry";

    private static Building PrepareQuarryAssignmentFixture(Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        if (DefDatabase<ThingDef>.GetNamedSilentFail(QuarryFixtureDef) is not { } def ||
            def.GetCompProperties<CompProperties_AssignableToPawn>()?.compClass != typeof(CompAssignableToPawn)) return null;
        var site = FindBuildingSite(map, footprint, def);
        if (!site.Building.IsValid) return null;

        var quarry = (Building)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
        created.Add(quarry);
        quarry.SetFaction(Faction.OfPlayer);
        // Initialize a loaded quarry so its construction does not excavate the test map.
        return (Building)GenSpawn.Spawn(quarry, site.Building, map, Rot4.North, respawningAfterLoad: true);
    }

    private static void DestroyQuarryAssignmentFixture(Building quarry)
    {
        // Quarry demolition changes terrain and posts a tutorial letter. The fixture never excavated the ground.
        var baseDestroy = AccessTools.DeclaredMethod(typeof(Building), nameof(Building.Destroy), new[] { typeof(DestroyMode) });
        var thunk = new DynamicMethod("DestroyQuarryFixture", typeof(void), new[] { typeof(Building), typeof(DestroyMode) });
        var il = thunk.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call, baseDestroy);
        il.Emit(OpCodes.Ret);
        var destroy = (Action<Building, DestroyMode>)thunk.CreateDelegate(typeof(Action<Building, DestroyMode>));
        destroy(quarry, DestroyMode.Vanish);
    }
}
