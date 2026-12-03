using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Verse;

namespace Multiplayer.Client.Desyncs;

internal static class QuicktestHangWatch
{
    private const int HangThresholdSeconds = 8;
    private static readonly bool Enabled = IntPtr.Size == 8 && Environment.OSVersion.Platform == PlatformID.Win32NT
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HSK_LAB_TEST_TOKEN"));

    private static long lastPulse;
    private static int lastTick;
    private static bool started;

    public static void Pulse()
    {
        if (!Enabled)
            return;

        Volatile.Write(ref lastTick, TickPatch.Timer);
        Interlocked.Exchange(ref lastPulse, Stopwatch.GetTimestamp());
        if (started || Multiplayer.Client == null || Current.ProgramState != ProgramState.Playing)
            return;

        started = true;
        var path = Path.Combine(GenFilePaths.SaveDataFolderPath, "Quicktest-Hang.log");
        uint threadId = WindowsThreadSampler.GetCurrentThreadId();
        try
        {
            File.WriteAllText(path, $"Quicktest hang monitor started at {DateTime.UtcNow:O}, main thread {threadId}.\n");
            new Thread(() => Watch(path, threadId)) { IsBackground = true, Name = "Quicktest hang monitor" }.Start();
        }
        catch (Exception exception)
        {
            Log.Warning($"HSK Lab could not start the Quicktest hang monitor: {exception.Message}");
        }
    }

    private static void Watch(string path, uint threadId)
    {
        try
        {
            using var sampler = new WindowsThreadSampler(threadId);
            var gate = new HangSampleGate();
            var addresses = new long[12];
            while (true)
            {
                Thread.Sleep(1000);
                long pulse = Interlocked.Read(ref lastPulse);
                long now = Stopwatch.GetTimestamp();
                int sample = gate.NextSample(pulse, now, HangThresholdSeconds * Stopwatch.Frequency, Stopwatch.Frequency);
                if (sample == 0)
                    continue;

                int count = sampler.Capture(addresses);
                if (pulse != Interlocked.Read(ref lastPulse))
                    continue;

                double elapsed = (now - pulse) / (double)Stopwatch.Frequency;
                File.AppendAllText(path, $"\n{DateTime.UtcNow:O} sample {sample}, no frame for {elapsed:F1}s, last sync tick {Volatile.Read(ref lastTick)}\n");
                AppendSample(path, addresses, count);
            }
        }
        catch (Exception exception)
        {
            try { File.AppendAllText(path, $"Hang monitor stopped: {exception}\n"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void AppendSample(string path, long[] addresses, int count)
    {
        if (count == 0)
        {
            File.AppendAllText(path, "The main thread context could not be sampled.\n");
            return;
        }

        var raw = new StringBuilder("Addresses (instruction first, then possible callers):");
        for (int i = 0; i < count; i++)
            raw.Append($" 0x{addresses[i]:X}");
        File.AppendAllText(path, raw.AppendLine().ToString());

        // Resolve the JIT addresses only after the main thread is running again.
        for (int i = 0; i < count; i++)
        {
            string method = Native.MethodNameFromAddr(addresses[i], harmonyOriginals: false);
            if (!string.IsNullOrEmpty(method))
                File.AppendAllText(path, $"#{i} {method}\n");
        }
    }
}
