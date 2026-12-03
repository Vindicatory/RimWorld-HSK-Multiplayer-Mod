using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

[StaticConstructorOnStartup]
internal static class HskSkillLearningFix
{
    static HskSkillLearningFix()
    {
        var original = AccessTools.Method(typeof(SkillRecord), nameof(SkillRecord.Learn), new[] { typeof(float), typeof(bool), typeof(bool) });
        var skillDecay = Harmony.GetPatchInfo(original)?.Transpilers.FirstOrDefault(patch =>
            patch.PatchMethod.DeclaringType?.FullName == "SK.SkillDecayPatch" && patch.PatchMethod.Name == "LossThresholdReroute");
        if (skillDecay == null)
            return;

        try
        {
            new Harmony("hsk-lab.skill-learning").Patch(original, transpiler: new HarmonyMethod(
                typeof(SkillLearningTimestampIl), nameof(SkillLearningTimestampIl.ReserveDefaultLabel))
            {
                priority = Priority.First,
                before = new[] { skillDecay.owner }
            });
            Log.Message("HSK Lab repaired the branch labels used by Core_SK skill learning.");
        }
        catch (Exception exception)
        {
            Log.Error($"HSK Lab could not repair the Core_SK skill learning patch: {exception}");
        }
    }
}
