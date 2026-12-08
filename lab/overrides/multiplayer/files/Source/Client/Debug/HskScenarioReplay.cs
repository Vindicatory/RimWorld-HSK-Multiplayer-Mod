namespace Multiplayer.Client;

internal static class HskLiveCheckBudget
{
    internal static bool MissingFiringLane(bool awaitingBurst, bool reserved, bool searched, bool found, bool issued) =>
        awaitingBurst && !reserved && searched && !found && !issued;

    // A refill can complete on the tick the reload job loses its time extension.
    internal static bool CanObserveTurret(bool timedOut, bool awaitingReload) => !timedOut || awaitingReload;

    internal static bool ActiveReloadToil(int ticksLeft, bool moving) => moving || ticksLeft > 0;

    internal static bool Expired(int mapTicks, int sessionTicks, bool full, bool reloadInProgress = false, long reloadDeadline = 0) => full
        ? mapTicks >= (reloadInProgress ? System.Math.Max(2400L, reloadDeadline) : 1800) || sessionTicks >= 7200
        : sessionTicks >= 900;
}

internal sealed class HskReloadWait
{
    private int jobId = -1;
    private long deadline;
    private int travelJob = -1;
    private int leg = -1;
    private int fewestNodes = int.MaxValue;
    private long travelDeadline;

    // CE walks to its chosen ammo stack, then carries it back before starting timed work.
    internal long ObserveTravel(int elapsed, int job, bool carrying, int nodesLeft)
    {
        if (travelJob >= 0 && travelJob != job) return 0;
        int currentLeg = carrying ? 1 : 0;
        if (nodesLeft > 0 && (currentLeg > leg || currentLeg == leg && nodesLeft < fewestNodes))
        {
            travelJob = job;
            leg = currentLeg;
            fewestNodes = nodesLeft;
            travelDeadline = (long)elapsed + 300;
        }
        return travelDeadline;
    }

    // CE calculates the wait from the operator's reload speed. Capture it once so a stuck toil cannot extend itself.
    internal long Deadline(int elapsed, int job, int ticksLeft)
    {
        if (jobId < 0)
        {
            if (ticksLeft <= 0) return 0;
            jobId = job;
            deadline = (long)elapsed + ticksLeft + 30;
        }
        return jobId == job ? deadline : 0;
    }
}

internal sealed record HskMapEventProbe(int StartedAt, int PreviousTimestamp)
{
    internal bool Observed(int timestamp) => timestamp != PreviousTimestamp && timestamp >= StartedAt;

    internal (string Status, string Reason) ObserveCalming(int? timestamp, bool counselorIncapacitated,
        bool subjectIncapacitated, bool subjectInMentalState, bool timedOut)
    {
        if (timestamp is { } observed && Observed(observed)) return ("PASS", "attempt-observed");
        if (timestamp == null) return ("SKIP", "subject-mind-state-unavailable");
        if (counselorIncapacitated) return ("SKIP", "counselor-incapacitated");
        if (subjectIncapacitated) return ("SKIP", "subject-incapacitated");
        if (!subjectInMentalState) return ("SKIP", "subject-no-longer-in-mental-state");
        return timedOut ? ("FAIL", "attempt-timeout") : (null, null);
    }
}

internal sealed class HskScenarioReplay(int startedAt, int expectedPlayer)
{
    private const int Timeout = 180;
    private const int ObserveFor = 6;
    private int count;
    private bool wrongPlayer;
    private bool wrongTarget;

    public int Tick { get; private set; } = -1;

    public void Observe(int player, int tick, bool matchesTarget = true)
    {
        if (count++ == 0)
            Tick = tick;
        wrongPlayer |= player != expectedPlayer;
        wrongTarget |= !matchesTarget;
    }

    // Null means the command is still in flight or within the duplicate observation window.
    public string Result(int tick)
    {
        if (count == 0)
            return tick - startedAt >= Timeout ? "missing-command" : null;
        if (wrongPlayer)
            return "wrong-player";
        if (wrongTarget)
            return "wrong-target";
        if (count > 1)
            return "duplicate-command";
        return tick - Tick >= ObserveFor ? "replayed" : null;
    }
}
