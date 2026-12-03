using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Client.Desyncs;

internal static class LoadTickDiagnostics
{
    private const int MaxPawnDetails = 80;

    public static void Tick(ITickable tickable)
    {
        var sync = Multiplayer.game?.sync;
        if (tickable is not AsyncTimeComp map || sync?.ShouldCollect != true || Multiplayer.GameComp?.debugMode != true)
        {
            tickable.Tick();
            return;
        }

        string report = null;
        try
        {
            report = Capture(map);
        }
        catch (Exception exception)
        {
            Log.Warning($"HSK Lab could not capture the pre-tick state of map {map.TickableId}: {exception}");
        }

        // The normal tick creates the sync opinion. Keep diagnostics out of its serialized state and checks.
        tickable.Tick();
        if (report != null && sync.currentOpinion is { } opinion)
        {
            opinion.loadTickDiagnostics ??= new Dictionary<int, string>();
            opinion.loadTickDiagnostics[map.TickableId] = report;
        }
    }

    private static string Capture(AsyncTimeComp map)
    {
        var report = new StringBuilder();
        var ids = Find.UniqueIDsManager;
        report.AppendLine($"Map {map.TickableId}, sync tick {TickPatch.Timer}, map tick {map.mapTicks}, RNG {map.randState:X16}");
        report.AppendLine($"nextThingID={ids.nextThingID} nextJobID={ids.nextJobID}");

        AppendTickList(report, "normal", map.tickListNormal);
        AppendTickList(report, "rare", map.tickListRare);
        AppendTickList(report, "long", map.tickListLong);

        var pawns = map.tickListNormal.thingLists[0].Concat(map.tickListNormal.thingsToRegister)
            .OfType<Pawn>().Where(pawn => pawn.Spawned).Distinct().ToArray();
        report.AppendLine($"Pawn queue: {string.Join(",", pawns.Take(MaxPawnDetails).Select(pawn => pawn.thingIDNumber))}");
        var details = pawns.OrderBy(pawn => pawn.thingIDNumber).Select(DescribePawn).ToArray();
        report.AppendLine($"Pawns: {details.Length}, state={LoadTickReport.Hash(details)} (showing up to {MaxPawnDetails})");
        foreach (var line in details.Take(MaxPawnDetails))
            report.AppendLine(line);

        return report.ToString();
    }

    private static void AppendTickList(StringBuilder report, string name, TickList ticks)
    {
        AppendQueue(report, $"{name}.registered", ticks.thingLists.SelectMany(bucket => bucket));
        AppendQueue(report, $"{name}.pendingAdd", ticks.thingsToRegister);
        AppendQueue(report, $"{name}.pendingRemove", ticks.thingsToDeregister);
    }

    private static void AppendQueue(StringBuilder report, string name, IEnumerable<Thing> things)
    {
        var (count, membership, order) = LoadTickReport.Fingerprint(things.Select(thing => thing.thingIDNumber).ToArray());
        report.AppendLine($"{name}: count={count} membership={membership} order={order}");
    }

    private static string DescribePawn(Pawn pawn)
    {
        var path = pawn.pather;
        string identity = $"{pawn.thingIDNumber} {pawn.def.defName} pos={Cell(pawn.Position)} job={pawn.CurJob?.def?.defName}";
        if (path == null)
            return identity;

        var nodes = path.curPath?.NodesReversed;
        string route = nodes == null ? "none" : $"{nodes.Count}/{LoadTickReport.Hash(nodes.Select(Cell))}";
        string movement = FormattableString.Invariant($" next={Cell(path.nextCell)} cost={path.nextCellCostLeft:R}/{path.nextCellCostTotal:R}");
        return identity + movement + $" moving={path.Moving} dest={Cell(path.Destination.Cell)} target={path.Destination.Thing?.thingIDNumber ?? -1} path={route}";
    }

    private static string Cell(IntVec3 cell) => FormattableString.Invariant($"{cell.x},{cell.z}");
}
