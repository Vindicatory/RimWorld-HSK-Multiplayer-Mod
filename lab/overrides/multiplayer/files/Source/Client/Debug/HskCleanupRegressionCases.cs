using System.Collections.Generic;
using Multiplayer.API;
using Verse;
using Verse.AI;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void ProbeJoblessPathFailure(Pawn pawn)
    {
        if (!Multiplayer.ExecutingCmds || !HskFullQuicktest.Active || ActiveFixtures is not { } fixtures ||
            !ReferenceEquals(fixtures.ExtraFixtures.GetValueOrDefault("mp-device-advanced-worker"), pawn)) return;

        HskFullGameplay.StopFixtureJob(pawn);
        pawn.pather.PatherFailed();
    }

    private sealed partial class Run
    {
        private Prepared JoblessPathCleanup()
        {
            if (AdvancedFixture("worker") is not Pawn { Spawned: true, pather: not null, jobs: not null } worker)
                return Prepared.Skip("no-path-cleanup-worker");

            var command = Command(typeof(HskCommandScenarios), nameof(ProbeJoblessPathFailure));
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, command, () => new object[] { worker },
                    () => (worker.jobs.curDriver == null && !worker.pather.Moving).ToString(), "True"),
            }), worker.thingIDNumber);
        }
    }
}
