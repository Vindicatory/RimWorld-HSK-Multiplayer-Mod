using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareMultiplayerCombatFixtures(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        Add("mp-ce-interceptor", "HSK_QuicktestCiws");
        if (Add("mp-ce-artillery", "Turret_Mortar") is { } mortar)
        {
            var ammo = AccessTools.Property(mortar.GetType(), "CompAmmo")?.GetValue(mortar);
            if (ammo != null && AccessTools.Property(ammo.GetType(), "Props").GetValue(ammo) is { } props &&
                AccessTools.Field(props.GetType(), "ammoSet")?.GetValue(props) is { } set &&
                AccessTools.Field(set.GetType(), "ammoTypes")?.GetValue(set) is IList { Count: > 0 } links)
            {
                var rounds = AccessTools.Field(links[0].GetType(), "ammo").GetValue(links[0]);
                AccessTools.Method(ammo.GetType(), "ResetAmmoCount").Invoke(ammo, new[] { rounds });
            }
        }

        Building Add(string key, string name)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(name) is not { } def) return null;
            var site = FindBuildingSite(map, footprint, def);
            if (!site.Building.IsValid) return null;
            var building = SpawnBuilding(map, def, site.Building, Faction.OfPlayer, created);
            if (building.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            game.ExtraFixtures[key] = building;
            game.ExtraIds.Add(building.thingIDNumber);
            return building;
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared ArtilleryWorldOrder()
        {
            if (OrderFixture("mp-ce-artillery") is not Building mortar ||
                !Ce("Building_TurretGunCE").IsInstanceOfType(mortar) || (float)Property(mortar, "MaxWorldRange") < 1f)
                return Prepared.Skip("no-world-range-artillery");
            int tile = FindUnoccupiedNeighbor(map);
            if (tile < 0) return Prepared.Skip("no-neighboring-test-tile");
            GlobalTargetInfo Target() => (GlobalTargetInfo)Field(mortar, "globalTargetInfo");
            var attack = Command(typeof(HskCeArtilleryPatch), "OrderWorldAttack");
            var reset = Command(Ce("Building_TurretGunCE"), "SyncedResetForcedTarget");
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, attack, () => new object[] { mortar, new GlobalTargetInfo(tile), LocalTargetInfo.Invalid },
                    () => (Target().IsValid && Target().Tile == tile).ToString(), "True"),
                InvokeStep(0, mortar, reset, () => Array.Empty<object>(), () => Target().IsValid.ToString(), "False"),
            }), mortar.thingIDNumber);
        }
    }
}
