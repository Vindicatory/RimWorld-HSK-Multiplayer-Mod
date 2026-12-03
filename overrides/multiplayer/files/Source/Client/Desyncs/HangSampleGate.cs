namespace Multiplayer.Client.Desyncs;

internal sealed class HangSampleGate
{
    private long observedPulse = -1;
    private long lastSample;
    private int samples;

    public int NextSample(long pulse, long now, long threshold, long interval)
    {
        if (pulse != observedPulse)
        {
            observedPulse = pulse;
            samples = 0;
        }

        if (now - pulse < threshold || samples == 3 || (samples > 0 && now - lastSample < interval))
            return 0;

        lastSample = now;
        return ++samples;
    }
}
