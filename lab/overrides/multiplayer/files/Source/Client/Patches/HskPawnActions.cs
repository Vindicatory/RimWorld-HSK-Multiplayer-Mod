using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskFinishOff
{
    private static bool Shared => Multiplayer.Client != null || Multiplayer.reloading;

    private static Verb SelectMeleeVerb(Pawn_MeleeVerbs meleeVerbs, Thing target)
    {
        Verb best = null;
        float bestWeight = 0;
        if (meleeVerbs == null || target == null)
            return null;

        // The normal selector can return a cached verb or advance the map RNG while building a float menu.
        foreach (var entry in meleeVerbs.GetUpdatedAvailableVerbsList(false))
        {
            var weight = entry.GetSelectionWeight(target);
            if (weight > bestWeight || (weight == bestWeight && best != null &&
                string.CompareOrdinal(entry.verb.GetUniqueLoadID(), best.GetUniqueLoadID()) < 0))
            {
                best = entry.verb;
                bestWeight = weight;
            }
        }
        return best;
    }

    [HarmonyPatch]
    internal static class JobCreation
    {
        static MethodBase TargetMethod() =>
            AccessTools.TypeByName("AllowTool.WorkGiver_FinishOff") is { } type
                ? AccessTools.DeclaredMethod(type, "JobOnThing", new[] { typeof(Pawn), typeof(Thing), typeof(bool) })
                : null;

        static bool Prepare() => TargetMethod() != null;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(Pawn_MeleeVerbs), nameof(Pawn_MeleeVerbs.TryGetMeleeVerb));
            var replacement = AccessTools.Method(typeof(JobCreation), nameof(Probe));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        static Verb Probe(Pawn_MeleeVerbs meleeVerbs, Thing target) =>
            Shared ? SelectMeleeVerb(meleeVerbs, target) : meleeVerbs.TryGetMeleeVerb(target);

        static void Postfix(Job __result)
        {
            if (Shared && __result != null)
                __result.verbToUse = null;
        }
    }

    [HarmonyPatch]
    internal static class Strike
    {
        private static readonly MethodBase Callback = FindCallback();
        private static readonly FieldInfo Driver = Callback == null ? null : AccessTools.DeclaredField(Callback.DeclaringType, "<>4__this");

        private static MethodBase FindCallback()
        {
            var driver = AccessTools.TypeByName("AllowTool.JobDriver_FinishOff");
            var verb = AccessTools.DeclaredField(typeof(Job), nameof(Job.verbToUse));
            return driver?.GetNestedTypes(BindingFlags.NonPublic)
                .Where(closure => AccessTools.DeclaredField(closure, "<>4__this")?.FieldType == driver)
                .SelectMany(AccessTools.GetDeclaredMethods)
                .SingleOrDefault(method => method.Name.StartsWith("<MakeNewToils>b__", System.StringComparison.Ordinal) &&
                    Enumerable.Any(PatchProcessor.GetOriginalInstructions(method), instruction => instruction.LoadsField(verb)));
        }

        static MethodBase TargetMethod() => Callback;

        static bool Prepare() => TargetMethod() != null;

        static void Prefix(object __instance, out (Job Job, Verb Verb) __state)
        {
            __state = default;
            if (!Shared)
                return;

            var driver = (JobDriver)Driver.GetValue(__instance);
            var job = driver.job;
            __state = (job, job.verbToUse);
            job.verbToUse = SelectMeleeVerb(driver.pawn.meleeVerbs, job.targetA.Thing);
        }

        static void Finalizer((Job Job, Verb Verb) __state)
        {
            if (__state.Job != null)
                __state.Job.verbToUse = __state.Verb;
        }
    }

    [HarmonyPatch(typeof(Job), nameof(Job.ExposeData))]
    internal static class JobSave
    {
        private delegate void VerbReference(ref Verb verb, string label, bool saveDestroyedThings);

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = ((VerbReference)Scribe_References.Look<Verb>).Method;
            var replacement = AccessTools.Method(typeof(JobSave), nameof(Look));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(original))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.operand = replacement;
                }
                yield return instruction;
            }
        }

        static void Look(ref Verb verb, string label, bool saveDestroyedThings, Job job)
        {
            // Job reads its verb before its def during LoadingVars in RimWorld 1.5.
            var defName = Scribe.mode == LoadSaveMode.LoadingVars
                ? Scribe.loader.curXmlParent?["def"]?.InnerText
                : job.def?.defName;
            if (!Shared || defName != "FinishOffPawn")
            {
                Scribe_References.Look(ref verb, label, saveDestroyedThings);
                return;
            }

            // Old saves can contain a melee verb ID that the pawn never registered on reload.
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                Verb empty = null;
                Scribe_References.Look(ref empty, label, saveDestroyedThings);
            }
            else if (Scribe.mode is LoadSaveMode.LoadingVars or LoadSaveMode.ResolvingCrossRefs)
                verb = null;
        }
    }
}

[HarmonyPatch(typeof(BedUtility), nameof(BedUtility.WillingToShareBed))]
internal static class HskBedWillingness
{
    static void Prefix(ref Pawn pawn1, ref Pawn pawn2, out bool __state)
    {
        __state = Multiplayer.Client != null && pawn1 != pawn2;
        if (!__state)
            return;

        if (pawn1.thingIDNumber > pawn2.thingIDNumber)
            (pawn1, pawn2) = (pawn2, pawn1);

        // Ideology chance precepts can be queried by both the UI and the current bed toil.
        Rand.PushState(Gen.HashCombineInt(pawn1.thingIDNumber, pawn2.thingIDNumber));
    }

    static void Finalizer(bool __state)
    {
        if (__state)
            Rand.PopState();
    }
}

internal static class HskFishBedCache
{
    internal static int Remove(Harmony harmony)
    {
        var cache = AccessTools.TypeByName("PerformanceFish.ThingCompCaching+CompAssignableToPawn_Bed_Patch");
        var eligibility = AccessTools.DeclaredMethod(typeof(CompAssignableToPawn_Bed), "IdeoligionForbids");
        if (cache == null || eligibility == null || Harmony.GetPatchInfo(eligibility) is not { } patches)
            return 0;

        // The cache can be populated by the interface and expires on a timer local to that evaluation.
        var hooks = patches.Prefixes.Concat(patches.Postfixes).Where(patch => patch.PatchMethod.DeclaringType == cache).ToArray();
        foreach (var hook in hooks)
            harmony.Unpatch(eligibility, hook.PatchMethod);
        return hooks.Length;
    }
}

[HarmonyPatch]
internal static class HskDegradationMeleeJam
{
    static MethodBase TargetMethod() => AccessTools.TypeByName("Degradation.Harmony.Harmony") is { } type
        ? AccessTools.DeclaredMethod(type, "TryCastShot_PreFix", new[] { typeof(Verb) }) : null;

    static bool Prepare() => TargetMethod() != null;

    static bool Prefix(Verb __0, ref bool __result)
    {
        // CE can strike with a ranged weapon. Its melee verb cannot jam the weapon's firing mechanism.
        if (Multiplayer.Client == null || !__0.IsMeleeAttack)
            return true;

        __result = true;
        return false;
    }
}
