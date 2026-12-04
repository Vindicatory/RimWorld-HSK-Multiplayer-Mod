using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static class HskCommandFixtures
{
    [DebugAction("HSK Multiplayer Lab", "Place command test fixtures", actionType = DebugActionType.ToolMap,
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void Place()
    {
        if (!Multiplayer.ExecutingCmds || Multiplayer.MapContext is not { } map ||
            Multiplayer.GameComp?.debugMode != true || TickPatch.Simulating || Multiplayer.IsReplay)
            return;

        var turretDef = DefDatabase<ThingDef>.GetNamedSilentFail("Turret_KPV");
        var wreckDef = DefDatabase<ThingDef>.GetNamedSilentFail("ShipWreckLanded");
        if (turretDef == null || wreckDef == null)
        {
            Log.Warning("HSK test fixtures require the KPV turret and HSK ship wreck definitions.");
            return;
        }

        var origin = UI.MouseCell();
        var turretCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(turretDef, cell, map), IntVec3.Invalid);
        if (!turretCell.IsValid)
        {
            Log.Warning("HSK test fixtures need open ground near the cursor.");
            return;
        }

        var turretRect = GenAdj.OccupiedRect(turretCell, Rot4.North, turretDef.Size);
        var wreckCell = GenRadial.RadialCellsAround(origin, 12f, true)
            .FirstOrFallback(cell => Fits(wreckDef, cell, map) &&
                !GenAdj.OccupiedRect(cell, Rot4.North, wreckDef.Size).Any(turretRect.Contains), IntVec3.Invalid);
        if (!wreckCell.IsValid)
        {
            Log.Warning("HSK test fixtures need adjacent open ground for the wreck.");
            return;
        }

        var turret = ThingMaker.MakeThing(turretDef, GenStuff.DefaultStuffFor(turretDef));
        turret.SetFaction(Faction.OfPlayer);
        var wreck = ThingMaker.MakeThing(wreckDef, GenStuff.DefaultStuffFor(wreckDef));
        GenSpawn.Spawn(turret, turretCell, map, Rot4.North);
        GenSpawn.Spawn(wreck, wreckCell, map, Rot4.North);
        Log.Message($"HSK_FIXTURE map={map.uniqueID} turret={turret.thingIDNumber} wreck={wreck.thingIDNumber}");
    }

    private static bool Fits(ThingDef def, IntVec3 cell, Map map) =>
        GenAdj.OccupiedRect(cell, Rot4.North, def.Size).All(position =>
            position.InBounds(map) && position.Standable(map) && !position.Fogged(map) && position.GetThingList(map).Count == 0);
}
