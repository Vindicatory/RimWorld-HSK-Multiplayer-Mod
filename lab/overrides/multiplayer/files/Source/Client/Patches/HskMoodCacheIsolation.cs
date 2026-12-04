using HarmonyLib;
using RimWorld;

namespace Multiplayer.Client.Patches;

[HarmonyPatch(typeof(Need_Mood), nameof(Need_Mood.CurInstantLevel), MethodType.Getter)]
internal static class HskMoodCacheIsolation
{
    static void Prefix(int ___lastInstantMoodCheckTick, float ___lastInstantMood,
        out (bool Restore, int Tick, float Mood) __state) =>
        __state = (Multiplayer.Client != null && Multiplayer.InInterface && !Multiplayer.reloading,
            ___lastInstantMoodCheckTick, ___lastInstantMood);

    static void Finalizer(ref int ___lastInstantMoodCheckTick, ref float ___lastInstantMood,
        (bool Restore, int Tick, float Mood) __state)
    {
        // An interface read must not supply the cached input to the next NeedInterval on this tick.
        if (__state.Restore)
        {
            ___lastInstantMoodCheckTick = __state.Tick;
            ___lastInstantMood = __state.Mood;
        }
    }
}
