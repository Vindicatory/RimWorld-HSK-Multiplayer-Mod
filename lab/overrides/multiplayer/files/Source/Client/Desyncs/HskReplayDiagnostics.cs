using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Saving;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Desyncs;

[HarmonyPatch]
internal static class HskReplayDiagnostics
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.DeclaredMethod(typeof(Autotests_ColonyMaker), nameof(Autotests_ColonyMaker.MakeColony));
        yield return AccessTools.DeclaredMethod(typeof(HskTestBattle), "SpawnBattle");
        yield return AccessTools.DeclaredMethod(typeof(SaveLoad), nameof(SaveLoad.SaveAndReload));
        yield return AccessTools.DeclaredMethod(typeof(Loader), "PostLoad");
    }

    static void Prefix(MethodBase __originalMethod)
    {
        if (__originalMethod.Name != "PostLoad")
            Capture(__originalMethod.Name, "before");
    }

    static void Postfix(MethodBase __originalMethod) => Capture(__originalMethod.Name, "after");

    private static void Capture(string operation, string phase)
    {
        if (Multiplayer.Client == null || Multiplayer.GameComp?.debugMode != true)
            return;

        try
        {
            if (operation == nameof(SaveLoad.SaveAndReload))
            {
                var pane = (MainTabWindow_Inspect)MainButtonDefOf.Inspect.TabWindow;
                var pawns = Find.Selector.SelectedObjects.OfType<Pawn>().Select(p =>
                    $"{p.thingIDNumber}:story={p.story != null}:faction={p.Faction?.loadID}");
                var tabs = pane.CurTabs?.Select(tab => tab.GetType().Name) ?? Enumerable.Empty<string>();
                Log.Message($"HSK_UI_RELOAD {phase} player={Faction.OfPlayer?.loadID} selected=[{string.Join(",", pawns)}] open={pane.OpenTabType?.Name} tabs=[{string.Join(",", tabs)}] buttonColor={Widgets.NormalOptionColor}");
            }
            var ids = Find.UniqueIDsManager;
            var mapStates = Enumerable.OrderBy(Find.Maps, map => map.uniqueID).Select(DescribeMap);
            Log.Message(FormattableString.Invariant(
                $"HSK_REPLAY {operation}/{phase} tick={TickPatch.Timer} replay={TickPatch.Simulating} worldRng={Multiplayer.AsyncWorldTime.randState} activeRng={Rand.StateCompressed} nextThing={ids.nextThingID} nextJob={ids.nextJobID} maps=[{string.Join("; ", mapStates)}]"));
        }
        catch (Exception exception)
        {
            Log.WarningOnce($"HSK Lab could not capture replay boundary: {exception}", 64782150);
        }
    }

    private static string DescribeMap(Map map)
    {
        var time = map.AsyncTime();
        var roster = Enumerable.OrderBy(map.mapPawns.AllPawnsSpawned, pawn => pawn.thingIDNumber).Select(DescribePawn);
        return FormattableString.Invariant($"{map.uniqueID}:{time.mapTicks}:{time.randState}:{LoadTickReport.Hash(roster)}");
    }

    private static string DescribePawn(Pawn pawn)
    {
        var inventory = pawn.inventory?.innerContainer;
        var items = inventory == null ? Enumerable.Empty<string>() :
            Enumerable.OrderBy(inventory, item => item.thingIDNumber).Select(item => FormattableString.Invariant(
                $"{item.thingIDNumber}:{item.def.defName}:{item.stackCount}"));
        var weapon = pawn.equipment?.Primary;
        return FormattableString.Invariant(
            $"{pawn.thingIDNumber}|{pawn.kindDef?.defName}|{pawn.Position.x},{pawn.Position.z}|{pawn.CurJob?.def?.defName}#{pawn.CurJob?.loadID}|{weapon?.thingIDNumber}|{string.Join(",", items)}");
    }
}
