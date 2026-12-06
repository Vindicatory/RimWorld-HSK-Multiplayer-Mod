using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCoreSimulationRandom
{
    private const string Quake = "SK.Events.Ticker_EQcounter";
    private const string Nuclear = "SK.Events.NuclearStrikeIncoming";
    private const string Orbital = "SK.Events.OrbitalStrikeIncoming";
    private const string Razor = "SK.Events.RazorRainIncoming";
    private const string Meteor = "SK.Events.MeteorIncoming";
    private const string FishTrap = "SK.Building_FishTrap";

    private static readonly MethodInfo unityRange = AccessTools.Method(typeof(UnityEngine.Random), "Range", new[] { typeof(int), typeof(int) });
    private static readonly MethodInfo nextMax = AccessTools.Method(typeof(Random), "Next", new[] { typeof(int) });
    private static readonly MethodInfo nextRange = AccessTools.Method(typeof(Random), "Next", new[] { typeof(int), typeof(int) });

    private static readonly (Type Type, FieldInfo Counter)[] spawners = new[]
    {
        ("SK.Events.Thing_MeteorSpawner", "numMeteorEventCount"),
        ("SK.Events.Thing_RazorSpawner", "numRazorEventCount"),
    }.Select(spec => (Type: AccessTools.TypeByName(spec.Item1), Field: spec.Item2))
        .Where(spec => spec.Type != null)
        .Select(spec => (spec.Type, AccessTools.DeclaredField(spec.Type, spec.Field)))
        .Where(spec => spec.Item2?.FieldType == typeof(int)).ToArray();

    private static bool SharedGame => Multiplayer.Client != null || Multiplayer.reloading;

    private static MethodInfo Hook(string name) => AccessTools.DeclaredMethod(typeof(HskCoreSimulationRandom), name);

    private static IEnumerable<MethodBase> Methods(string typeName, params string[] names)
    {
        var type = AccessTools.TypeByName(typeName);
        if (type == null)
            yield break;
        foreach (string name in names)
            if (AccessTools.DeclaredMethod(type, name) is { } method)
                yield return method;
    }

    [HarmonyPatch]
    private static class RefuelWorkThrottle
    {
        private static readonly MethodInfo target = Methods("SK.Patch_JobGiver_Work_PawnCanUseWorkGiver", "Prefix")
            .OfType<MethodInfo>().SingleOrDefault(method => method.ReturnType == typeof(bool) &&
                method.GetParameters().Any(parameter => parameter.Name == "giver" && parameter.ParameterType.FullName == "RimWorld.WorkGiver"));
        private static readonly Assembly workGivers = target?.GetParameters().Single(parameter => parameter.Name == "giver").ParameterType.Assembly;
        private static readonly Type refuel = workGivers?.GetType("RimWorld.WorkGiver_Refuel");
        private static readonly Type turretRefuel = workGivers?.GetType("RimWorld.WorkGiver_Refuel_Turret");

        static bool Prepare() => target != null && refuel != null && turretRefuel != null;
        static MethodBase TargetMethod() => target;

        static bool Prefix(object giver, ref bool __result)
        {
            var worker = giver?.GetType();
            if (!SharedGame || worker == refuel || worker == turretRefuel)
                return true;

            // Core SK only throttles these two scanners. Its probe builds a discarded job for unrelated work givers.
            __result = true;
            return false;
        }
    }

    [HarmonyPatch]
    private static class SimulationRolls
    {
        static bool Prepare() => TargetMethods().Any();

        static IEnumerable<MethodBase> TargetMethods() => Methods(Quake, "SpawnSetup", "Tick")
            .Concat(Methods(Nuclear, "SpawnSetup"))
            .Concat(Methods(Orbital, "SpawnSetup"))
            .Concat(Methods(Razor, "SpawnSetup"))
            .Concat(Methods(FishTrap, "SpawnSetup", "PlaceProduct"))
            .Concat(spawners.SelectMany(spec => Methods(spec.Type.FullName, "TickRare",
                spec.Type.Name == "Thing_MeteorSpawner" ? "DoMeteorEvent" : "DoRazorRainEvent")));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(unityRange))
                    ReplaceCall(instruction, nameof(UnityRange));
                else if (instruction.Calls(nextMax))
                    ReplaceCall(instruction, nameof(NextMax));
                else if (instruction.Calls(nextRange))
                    ReplaceCall(instruction, nameof(NextRange));
                yield return instruction;
            }
        }
    }

    [HarmonyPatch]
    private static class ResumeSavedTimers
    {
        static bool Prepare() => TargetMethods().Any();

        static IEnumerable<MethodBase> TargetMethods() => new[] { Quake, Nuclear, Orbital, Razor, Meteor }
            .SelectMany(type => Methods(type, "SpawnSetup"));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase __originalMethod)
        {
            var body = instructions.ToList();
            var arguments = new[] { typeof(Map), typeof(bool) };
            var inherited = AccessTools.Method(__originalMethod.DeclaringType.BaseType, "SpawnSetup", arguments);
            var baseSpawn = AccessTools.DeclaredMethod(inherited.DeclaringType, "SpawnSetup", arguments);
            int index = body.FindIndex(instruction => instruction.opcode == OpCodes.Call && instruction.Calls(baseSpawn));
            if (index < 0 || index + 1 == body.Count)
                throw new InvalidOperationException($"Cannot locate base SpawnSetup in {__originalMethod.DeclaringType.FullName}.");

            // The pinned overrides only initialize their event after the base spawn has registered the thing.
            var initialize = generator.DefineLabel();
            body[index + 1].labels.Add(initialize);
            body.InsertRange(index + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, Hook(nameof(ResumeSavedState))),
                new CodeInstruction(OpCodes.Brfalse, initialize),
                new CodeInstruction(OpCodes.Ret),
            });
            return body;
        }
    }

    [HarmonyPatch]
    private static class ResumeFishTrap
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => Methods(FishTrap, "SpawnSetup").SingleOrDefault();

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var counter = AccessTools.DeclaredField(__originalMethod.DeclaringType, "ticksToCatch");
            var body = instructions.ToList();
            int index = body.FindIndex(instruction => instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, counter));
            if (index < 0)
                throw new InvalidOperationException("Cannot locate the fish trap's loaded countdown check.");

            // A trap at zero is ready to catch on its next tick. Leave the field and component setup intact.
            body.InsertRange(index + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, Hook(nameof(CatchCountdownForSpawnCheck))),
            });
            return body;
        }
    }

    [HarmonyPatch]
    private static class SpawnEventCounter
    {
        static bool Prepare() => TargetMethods().Any();

        static IEnumerable<MethodBase> TargetMethods() => spawners.SelectMany(spec => Methods(spec.Type.FullName, "SpawnSetup"));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var counter = spawners.Single(spec => spec.Type == __originalMethod.DeclaringType).Counter;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(nextRange))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Ldfld, counter);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    ReplaceCall(instruction, nameof(InitialEventCount));
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch]
    private static class SaveEventProgress
    {
        private static readonly FieldInfo nuclearSmoke = FindField(Nuclear, "tickssmoke");
        private static readonly FieldInfo nuclearWarning = FindField(Nuclear, "soundPlayed");

        static bool Prepare() => TargetMethods().Any();

        static IEnumerable<MethodBase> TargetMethods() => spawners
            .Select(spec => AccessTools.Method(spec.Type, "ExposeData", Type.EmptyTypes))
            .Where(method => method != null).Distinct().Concat(Methods(Nuclear, "ExposeData"));

        static void Postfix(Thing __instance)
        {
            if (Scribe.mode is not (LoadSaveMode.Saving or LoadSaveMode.LoadingVars))
                return;
            foreach (var (type, counter) in spawners)
            {
                if (!type.IsInstanceOfType(__instance))
                    continue;
                LookInt(__instance, counter, "hskMpEventsRemaining", -1);
                return;
            }
            if (nuclearSmoke?.DeclaringType.IsInstanceOfType(__instance) == true)
            {
                LookInt(__instance, nuclearSmoke, "hskMpSmokeTicks", 1200);
                if (nuclearWarning == null)
                    return;
                bool warned = (bool)nuclearWarning.GetValue(__instance);
                Scribe_Values.Look(ref warned, "hskMpImpactWarningShown", false);
                if (Scribe.mode == LoadSaveMode.LoadingVars)
                    nuclearWarning.SetValue(__instance, warned);
            }
        }
    }

    [HarmonyPatch]
    private static class QuakeIncidentTarget
    {
        static bool Prepare() => TargetMethods().Any();
        static IEnumerable<MethodBase> TargetMethods() => Methods(Quake, "ExecIncident");

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var viewedMap = AccessTools.PropertyGetter(typeof(Find), nameof(Find.CurrentMap));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(viewedMap))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    ReplaceCall(instruction, nameof(IncidentMap));
                }
                yield return instruction;
            }
        }
    }

    private static FieldInfo FindField(string typeName, string name) => AccessTools.TypeByName(typeName) is { } type
        ? AccessTools.DeclaredField(type, name) : null;

    private static void LookInt(Thing thing, FieldInfo field, string label, int defaultValue)
    {
        int value = (int)field.GetValue(thing);
        Scribe_Values.Look(ref value, label, defaultValue);
        if (Scribe.mode == LoadSaveMode.LoadingVars)
            field.SetValue(thing, value);
    }

    private static void ReplaceCall(CodeInstruction instruction, string name)
    {
        instruction.opcode = OpCodes.Call;
        instruction.operand = Hook(name);
    }

    private static bool ResumeSavedState(bool respawningAfterLoad) => respawningAfterLoad && SharedGame;

    private static int CatchCountdownForSpawnCheck(int ticks, bool respawningAfterLoad) =>
        ResumeSavedState(respawningAfterLoad) ? Math.Max(1, ticks) : ticks;

    private static int UnityRange(int min, int max) => SharedGame ? Rand.Range(min, max) : UnityEngine.Random.Range(min, max);

    private static int NextMax(Random random, int max) => SharedGame ? Rand.Range(0, max) : random.Next(max);

    private static int NextRange(Random random, int min, int max) => SharedGame ? Rand.Range(min, max) : random.Next(min, max);

    private static int InitialEventCount(Random random, int min, int max, int saved, bool respawningAfterLoad) =>
        // Older saves have no remaining count. Use a fixed fallback without spending a shared draw during load.
        ResumeSavedState(respawningAfterLoad) ? (saved < 0 ? min : saved) : NextRange(random, min, max);

    private static Map IncidentMap(Thing source) => SharedGame ? source.Map : Find.CurrentMap;
}
