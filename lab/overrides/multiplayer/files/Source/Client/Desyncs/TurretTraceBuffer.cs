using System;
using System.Collections.Generic;
using System.Text;

namespace Multiplayer.Client.Desyncs;

internal enum TurretTracePhase
{
    Tick,
    TryStartShoot,
    FindTarget,
    FindMultiVerbTarget,
    BeginBurst,
    BurstComplete,
    BeforeBurstShot,
    AfterBurstShot,
}

internal readonly record struct TurretBurstState(string VerbState, int ShotsLeft, int NextShot, string FireMode, bool HasCallback);

internal readonly record struct TurretTraceTarget(bool HasCell, int ThingId, int X, int Z)
{
    public override string ToString() => ThingId >= 0
        ? FormattableString.Invariant($"thing:{ThingId}")
        : HasCell ? FormattableString.Invariant($"cell:{X},{Z}") : "-";
}

internal readonly record struct TurretTraceState(
    TurretTraceTarget Target, TurretTraceTarget ForcedTarget, int OperatorId, int LastManTick,
    int WarmupTicks, int CooldownTicks, bool HoldFire, bool Reloading, int Ammo,
    float TopRotation, int IdleDelay, int IdleTurnTicks, bool IdleClockwise);

internal readonly record struct TurretTraceSample(
    int SyncTick, int MapId, int MapTick, int TurretId, string DefName, TurretTracePhase Phase, ulong Rng, TurretTraceState State,
    TurretBurstState? Burst = null);

internal sealed class TurretTraceBuffer
{
    internal const int Capacity = 2048;

    private readonly Queue<TurretTraceSample> samples = new();
    private int dropped;

    public void Add(TurretTraceSample sample)
    {
        if (samples.Count == Capacity)
        {
            samples.Dequeue();
            dropped++;
        }
        samples.Enqueue(sample);
    }

    public void MoveTo(TurretTraceBuffer destination)
    {
        destination.dropped += dropped;
        foreach (var sample in samples)
            destination.Add(sample);
        Clear();
    }

    public void Clear()
    {
        samples.Clear();
        dropped = 0;
    }

    public string Format(int startTick)
    {
        if (samples.Count == 0)
            return string.Empty;

        var text = new StringBuilder();
        text.Append("\n\n=== Combat Extended turret state before decisions ===\n");
        text.AppendLine(FormattableString.Invariant($"opinionStart={startTick} samples={samples.Count} dropped={dropped}"));
        foreach (var sample in samples)
        {
            var state = sample.State;
            text.Append(FormattableString.Invariant($"sync={sample.SyncTick} map={sample.MapId} mapTick={sample.MapTick} turret={sample.DefName}#{sample.TurretId} phase={sample.Phase} rng={sample.Rng:X16}"));
            text.Append(FormattableString.Invariant($" target={state.Target} forced={state.ForcedTarget} operator={state.OperatorId} lastManTick={state.LastManTick} warmup={state.WarmupTicks} cooldown={state.CooldownTicks}"));
            text.Append(FormattableString.Invariant($" holdFire={state.HoldFire} reloading={state.Reloading} ammo={state.Ammo} topRotation={state.TopRotation:R} idleDelay={state.IdleDelay} idleTurnTicks={state.IdleTurnTicks} idleClockwise={state.IdleClockwise}"));
            if (sample.Burst is { } burst)
                text.Append(FormattableString.Invariant($" verb={burst.VerbState} shotsLeft={burst.ShotsLeft} nextShot={burst.NextShot} fireMode={burst.FireMode} burstCallback={burst.HasCallback}"));
            text.AppendLine();
        }
        return text.ToString();
    }
}
