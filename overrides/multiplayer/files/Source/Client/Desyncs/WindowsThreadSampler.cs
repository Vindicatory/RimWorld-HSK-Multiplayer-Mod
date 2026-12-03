using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Multiplayer.Client.Desyncs;

internal sealed unsafe class WindowsThreadSampler : IDisposable
{
    private const int ContextSize = 1232;
    private const int ContextFlagsOffset = 48;
    private const int StackPointerOffset = 152;
    private const int FramePointerOffset = 160;
    private const int InstructionPointerOffset = 248;
    private const int ContextControlAndInteger = 0x00100003;
    private const long MaxFrameDistance = 2 * 1024 * 1024;

    private readonly IntPtr process = GetCurrentProcess();
    private readonly IntPtr thread;

    public WindowsThreadSampler(uint threadId)
    {
        if (threadId == GetCurrentThreadId())
            throw new ArgumentException("A thread cannot sample its own suspended context.", nameof(threadId));

        const uint suspendAndGetContext = 0x0002 | 0x0008;
        thread = OpenThread(suspendAndGetContext, false, threadId);
        if (thread == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        // Resolve interop stubs before suspending a thread that might own a runtime lock.
        GetThreadContext(IntPtr.Zero, null);
        ReadProcessMemory(IntPtr.Zero, IntPtr.Zero, null, UIntPtr.Zero, out _);
        ResumeThread(IntPtr.Zero);
    }

    public int Capture(long[] instructions)
    {
        if (instructions.Length == 0)
            return 0;

        byte* buffer = stackalloc byte[ContextSize + 15];
        byte* context = (byte*)(((ulong)buffer + 15UL) & ~15UL);
        *(int*)(context + ContextFlagsOffset) = ContextControlAndInteger;
        long* frame = stackalloc long[2];
        uint previousSuspendCount = SuspendThread(thread);
        if (previousSuspendCount == uint.MaxValue)
            return 0;

        try
        {
            if (previousSuspendCount != 0 || !GetThreadContext(thread, context))
                return 0;

            instructions[0] = *(long*)(context + InstructionPointerOffset);
            int count = 1;
            long stack = *(long*)(context + StackPointerOffset);
            long next = *(long*)(context + FramePointerOffset);
            long limit = stack + MaxFrameDistance;
            while (count < instructions.Length && next >= stack && next < limit && (next & 7) == 0)
            {
                if (!ReadProcessMemory(process, (IntPtr)next, frame, (UIntPtr)16, out _) || frame[1] <= 0)
                    break;

                instructions[count++] = frame[1] - 1;
                stack = next + 16;
                next = frame[0];
            }

            return count;
        }
        finally
        {
            ResumeThread(thread);
        }
    }

    public void Dispose() => CloseHandle(thread);

    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenThread(uint desiredAccess, bool inheritHandle, uint threadId);

    [DllImport("kernel32.dll")]
    private static extern uint SuspendThread(IntPtr thread);

    [DllImport("kernel32.dll")]
    private static extern uint ResumeThread(IntPtr thread);

    [DllImport("kernel32.dll")]
    private static extern bool GetThreadContext(IntPtr thread, byte* context);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr source, void* target, UIntPtr size, out UIntPtr read);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
