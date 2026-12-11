using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace Multiplayer.Client.Patches;

[HarmonyPatch]
internal static class HskCeLiveInventory
{
    private static readonly Type inventoryType = AccessTools.TypeByName("CombatExtended.CompInventory");
    private static readonly Type ammoUserType = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
    private static readonly Type ammoType = AccessTools.TypeByName("CombatExtended.AmmoDef");
    private static readonly Type shootVerbType = AccessTools.TypeByName("CombatExtended.Verb_ShootCE");
    private static readonly MethodInfo startReload = ammoUserType == null ? null
        : AccessTools.DeclaredMethod(ammoUserType, "TryStartReload", Type.EmptyTypes);
    private static readonly MethodInfo resetRetarget = shootVerbType == null ? null
        : AccessTools.Method(shootVerbType, "resetRetarget", Type.EmptyTypes);
    private static readonly FieldInfo godMode = AccessTools.Field(typeof(DebugSettings), nameof(DebugSettings.godMode));
    private static readonly FieldInfo pickedUp = AccessTools.TypeByName("CombatExtended.HoldRecord") is { } record
        ? AccessTools.Field(record, "pickedUp") : null;
    private static readonly (string Field, string Reader)[] inventoryReads =
    {
        ("ammoListCached", nameof(Ammo)),
        ("meleeWeaponListCached", nameof(MeleeWeapons)),
        ("rangedWeaponListCached", nameof(RangedWeapons)),
    };

    static bool Prepare() => inventoryType != null && ammoUserType != null && ammoType != null;

    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (string name in new[] { "get_ammoList", "get_meleeWeaponList", "get_rangedWeaponList",
            "AmmoCountOfDef", "TryFindViableWeapon", "SwitchToNextViableWeapon", "TryFindRandomAOEWeapon" })
            if (AccessTools.DeclaredMethod(inventoryType, name) is { } method)
                yield return method;
        foreach (string name in new[] { "TryStartReload", "DoOutOfAmmoAction" })
            if (AccessTools.DeclaredMethod(ammoUserType, name, Type.EmptyTypes) is { } method)
                yield return method;
        if (pickedUp != null && AccessTools.DeclaredMethod(inventoryType, "UpdateInventory", Type.EmptyTypes) is { } update)
            yield return update;
        if (shootVerbType != null && AccessTools.DeclaredMethod(shootVerbType, "Available", Type.EmptyTypes) is { } available)
            yield return available;
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod, ILGenerator generator)
    {
        foreach (var instruction in instructions)
        {
            if (__originalMethod.Name == "Available" &&
                ((startReload != null && instruction.Calls(startReload)) || (resetRetarget != null && instruction.Calls(resetRetarget))))
            {
                // A local availability check must not issue jobs or reset aim on just one peer.
                var skip = generator.DefineLabel();
                var continueAfterCall = generator.DefineLabel();
                yield return CodeInstruction.Call(typeof(HskCeLiveInventory), nameof(AllowAvailabilityEffects))
                    .MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                yield return new CodeInstruction(OpCodes.Brfalse, skip);
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Br, continueAfterCall);
                yield return new CodeInstruction(OpCodes.Pop).WithLabels(skip);
                yield return new CodeInstruction(OpCodes.Nop).WithLabels(continueAfterCall);
                continue;
            }
            if (__originalMethod.Name == "UpdateInventory")
            {
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, pickedUp))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.DeclaredMethod(typeof(HskCeLiveInventory), nameof(SetPickedUp));
                }
                yield return instruction;
                continue;
            }
            if (instruction.LoadsField(godMode))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.DeclaredMethod(typeof(HskCeLiveInventory), nameof(AllowLocalGodMode));
            }
            if (instruction.opcode == OpCodes.Ldfld && instruction.operand is FieldInfo field && field.DeclaringType == inventoryType)
            {
                var (_, reader) = inventoryReads.FirstOrDefault(entry => entry.Field == field.Name);
                if (reader != null)
                {
                    yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return instruction;
                    yield return CodeInstruction.Call(typeof(HskCeLiveInventory), reader);
                    continue;
                }
            }
            yield return instruction;
        }
    }

    private static bool SharedDecision => Multiplayer.reloading || (Multiplayer.Client != null && !Multiplayer.InInterface);
    private static bool AllowAvailabilityEffects() => !Multiplayer.InInterface;
    private static bool AllowLocalGodMode() => !SharedDecision && DebugSettings.godMode;

    private static void SetPickedUp(object record, bool value)
    {
        // The ammo display refreshes the cache from the interface. Only shared events may advance a saved pickup.
        if (Multiplayer.Client == null || SharedDecision)
            pickedUp.SetValue(record, value);
    }

    private static List<Thing> Ammo(ThingComp comp, List<Thing> cached) =>
        SharedDecision ? LiveItems(comp).Where(item => ammoType.IsInstanceOfType(item.def)).ToList() : cached;

    private static List<ThingWithComps> MeleeWeapons(ThingComp comp, List<ThingWithComps> cached) =>
        SharedDecision ? Weapons(comp, ranged: false) : cached;

    private static List<ThingWithComps> RangedWeapons(ThingComp comp, List<ThingWithComps> cached) =>
        SharedDecision ? Weapons(comp, ranged: true) : cached;

    private static List<ThingWithComps> Weapons(ThingComp comp, bool ranged) =>
        LiveItems(comp).OfType<ThingWithComps>().Where(item =>
            item.def.IsRangedWeapon == ranged && item.GetComp<CompEquippable>() != null).ToList();

    private static IEnumerable<Thing> LiveItems(ThingComp comp)
    {
        if (comp.parent is not Pawn pawn || pawn.inventory?.innerContainer is not { } contents)
            return Array.Empty<Thing>();

        // Inventory order can change during load. The shared thing ID gives candidate selection a stable order.
        return Enumerable.OrderBy(contents, item => item.thingIDNumber);
    }
}
