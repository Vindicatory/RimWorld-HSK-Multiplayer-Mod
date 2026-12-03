using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.API;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskCeLoadoutSync
{
    private static readonly Type loadout = AccessTools.TypeByName("CombatExtended.Loadout");
    private static readonly Type manager = loadout?.Assembly.GetType("CombatExtended.LoadoutManager");
    private static readonly Type dialog = loadout?.Assembly.GetType("CombatExtended.Dialog_ManageLoadouts");
    private static readonly PropertyInfo parent = loadout == null ? null : AccessTools.DeclaredProperty(loadout, "parentID");
    private static readonly FieldInfo id = loadout == null ? null : AccessTools.DeclaredField(loadout, "uniqueID");
    private static readonly MethodInfo byId = manager == null ? null : AccessTools.DeclaredMethod(manager, "GetLoadoutById");
    private static readonly MethodInfo currentLoadoutSetter = dialog == null ? null : AccessTools.DeclaredPropertySetter(dialog, "CurrentLoadout");

    private static object FindLoadout(int loadoutId) => byId.Invoke(null, new object[] { loadoutId });

    [HarmonyPatch]
    private static class ParentEdit
    {
        static bool Prepare() => parent?.SetMethod != null && id != null && byId != null;
        static MethodBase TargetMethod() => parent.SetMethod;

        static bool Prefix(object __instance, int __0)
        {
            if (!Multiplayer.ShouldSync || id.GetValue(__instance) is not int loadoutId
                || !ReferenceEquals(FindLoadout(loadoutId), __instance))
                return true;
            SetParent(loadoutId, __0);
            return false;
        }
    }

    [SyncMethod]
    private static void SetParent(int child, int requestedParent)
    {
        if (parent?.SetMethod == null || byId == null || FindLoadout(child) is not { } current)
            return;
        if (HskCeCommandRegistration.CanSetLoadoutParent(child, requestedParent,
            candidate => FindLoadout(candidate) is { } ancestor ? (int)parent.GetValue(ancestor) : null))
            parent.SetValue(current, requestedParent);
    }

    [HarmonyPatch]
    private static class RemoveFromPeerWithoutDialog
    {
        static bool Prepare() => currentLoadoutSetter != null && TargetMethod() != null;
        static MethodBase TargetMethod() => dialog == null ? null : AccessTools.DeclaredMethod(dialog, "RemoveLoadout");

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var setIfOpen = AccessTools.DeclaredMethod(typeof(RemoveFromPeerWithoutDialog), nameof(SetIfOpen));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(currentLoadoutSetter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = setIfOpen;
                }
                yield return instruction;
            }
        }

        private static void SetIfOpen(Window window, object next) => HskCeCommandRegistration.IfDialogOpen(window,
            open => currentLoadoutSetter.Invoke(open, new[] { next }));
    }
}
