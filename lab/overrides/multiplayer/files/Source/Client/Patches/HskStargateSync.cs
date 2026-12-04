using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

public sealed class HskStargateCargo : GameComponent
{
    internal List<Thing> Transit = new();
    internal int Owner = -1;

    public HskStargateCargo(Game game) { }

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref Transit, "transit", LookMode.Deep);
        Scribe_Values.Look(ref Owner, "ownerFaction", -1);
        Transit ??= new List<Thing>();
    }
}

internal static class HskStargateSync
{
    private static readonly Type gateType = AccessTools.TypeByName("SK.Building_Stargate");
    private static readonly string[] controls = { "AddColonist", "PowerRateIncrease", "PowerRateDecrease", "StargateDialOut", "StargateRecall" };
    private static readonly MethodInfo[] methods = controls.Select(name => gateType == null ? null : AccessTools.DeclaredMethod(gateType, name)).ToArray();
    private static readonly FieldInfo staged = Field("listOfBufferThings");
    private static readonly FieldInfo charge = Field("currentCapacitorCharge");
    private static readonly FieldInfo requirement = Field("requiredCapacitorCharge");
    private static readonly FieldInfo cached = Field("cachedCharge");
    private static readonly FieldInfo recall = Field("canRecall");
    private static readonly FieldInfo dial = Field("canDialOut");

    private static FieldInfo Field(string name) => gateType == null ? null : AccessTools.DeclaredField(gateType, name);
    private static HskStargateCargo Cargo => Current.Game?.GetComponent<HskStargateCargo>();
    private static bool Ready => staged != null && charge != null && requirement != null && cached != null && recall != null &&
        dial != null && methods.All(method => method != null);

    [HarmonyPatch]
    private static class Command
    {
        static bool Prepare() => Ready;
        static IEnumerable<MethodBase> TargetMethods() => methods;

        static bool Prefix(Building __instance, MethodBase __originalMethod)
        {
            int action = Array.IndexOf(controls, __originalMethod.Name);
            if (Multiplayer.ShouldSync)
            {
                Execute(__instance, action);
                return false;
            }
            if (action < 3 || (Multiplayer.Client == null && !(action == 4 && Cargo?.Transit.Count > 0)))
                return true;
            Transfer(__instance, action);
            return false;
        }
    }

    [SyncMethod]
    private static void Execute(Building gate, int action)
    {
        if (Ready && gate?.Spawned == true && gateType.IsInstanceOfType(gate) && action >= 0 && action < methods.Length)
            methods[action].Invoke(gate, null);
    }

    private static void Transfer(Building gate, int action)
    {
        var cargo = Cargo;
        int faction = gate.Faction?.loadID ?? -1;
        int available = (int)charge.GetValue(gate);
        int cost = (int)requirement.GetValue(gate);
        if (cargo == null || !gate.Spawned || available < cost)
            return;

        bool changed = action == 3
            ? HskStargateTransfer.TrySend((List<Thing>)staged.GetValue(gate), cargo.Transit, faction, ref cargo.Owner)
            : HskStargateTransfer.Recall(cargo.Transit, faction, ref cargo.Owner,
                thing => GenPlace.TryPlaceThing(thing, gate.Position + new IntVec3(0, 0, -2), gate.Map, ThingPlaceMode.Near)) > 0;
        if (changed)
        {
            charge.SetValue(gate, available - cost);
            gate.Map.mapDrawer.MapMeshDirty(gate.Position, MapMeshFlagDefOf.Things);
        }
        RefreshActions(gate, cargo);
    }

    private static void RefreshActions(Building gate, HskStargateCargo cargo)
    {
        cached.SetValue(gate, (int)charge.GetValue(gate) >= (int)requirement.GetValue(gate));
        recall.SetValue(gate, cargo.Transit.Count > 0 && cargo.Owner == gate.Faction?.loadID);
        dial.SetValue(gate, cargo.Transit.Count == 0 && ((List<Thing>)staged.GetValue(gate)).Count > 0);
    }

    [HarmonyPatch]
    private static class UpdateActions
    {
        static bool Prepare() => Ready && TargetMethod() != null;
        static MethodBase TargetMethod() => AccessTools.DeclaredMethod(gateType, "TickRare");

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var fileExists = AccessTools.DeclaredMethod(typeof(File), nameof(File.Exists));
            var check = AccessTools.DeclaredMethod(typeof(UpdateActions), nameof(CheckLocalRecallFile));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(fileExists))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = check;
                }
                yield return instruction;
            }
        }

        static bool CheckLocalRecallFile(string path) => Multiplayer.Client == null && File.Exists(path);

        static void Postfix(Building __instance)
        {
            if (Cargo is { } cargo && (Multiplayer.Client != null || cargo.Transit.Count > 0))
                RefreshActions(__instance, cargo);
        }
    }
}
