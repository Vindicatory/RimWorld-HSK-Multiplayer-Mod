using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Multiplayer.Client.Patches;

internal static class HskCeCommandRegistration
{
    private const string AttributeName = "CombatExtended.Compatibility.Multiplayer+SyncMethodAttribute";

    internal static void Register(Type type, Func<MethodInfo, bool> isRegistered, Action<MethodInfo, int, int[]> register)
    {
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                     BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(method => method.MetadataToken))
        {
            if (method.IsAbstract || method.ContainsGenericParameters || isRegistered(method))
                continue;
            var attribute = method.GetCustomAttributesData().FirstOrDefault(data => data.AttributeType.FullName == AttributeName);
            var parameters = method.GetParameters();
            if (attribute == null || parameters.Any(parameter => parameter.ParameterType.IsByRef) || !IsCommand(method))
                continue;

            int context = -1;
            int[] exposed = Array.Empty<int>();
            foreach (var named in attribute.NamedArguments)
            {
                if (named.MemberName == "syncContext" && named.TypedValue.Value is int value)
                    context = value;
                else if (named.MemberName == "exposeParameters" && named.TypedValue.Value is System.Collections.Generic.IList<CustomAttributeTypedArgument> arguments)
                    exposed = arguments.Select(argument => (int)argument.Value).ToArray();
            }
            if (exposed.All(index => index >= 0 && index < parameters.Length))
                register(method, context, exposed);
        }
    }

    // These two commands also return the new item for the issuing player's dialog.
    private static bool IsCommand(MethodInfo method) => method.ReturnType == typeof(void)
        || (method.DeclaringType?.FullName == "CombatExtended.Dialog_ManageLoadouts"
            && method.ReturnType.FullName == "CombatExtended.Loadout"
            && method.Name is "NewLoadout" or "CopyLoadout");

    internal static MethodInfo FindControl(Type type, string name, Func<MethodInfo, bool> isRegistered)
    {
        var method = type?.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
            BindingFlags.Static | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
        return method != null && method.ReturnType == typeof(void) && !isRegistered(method) ? method : null;
    }

    internal static (int LoadoutId, int Index) FindSlot(IList loadouts, object slot, Func<object, int> id,
        Func<object, IList> slots)
    {
        if (loadouts == null || slot == null)
            return (-1, -1);
        foreach (object loadout in loadouts)
        {
            int index = slots(loadout).IndexOf(slot);
            if (index >= 0)
                return (id(loadout), index);
        }
        return (-1, -1);
    }

    internal static T ReadSlot<T>(IList slots, int index) where T : class =>
        slots != null && index >= 0 && index < slots.Count ? slots[index] as T : null;

    internal static bool CanSetLoadoutParent(int child, int parent, Func<int, int?> parentOf)
    {
        var visited = new HashSet<int> { child };
        while (parent > 0)
        {
            if (!visited.Add(parent) || parentOf(parent) is not int next)
                return false;
            parent = next;
        }
        return parent == 0;
    }

    internal static void IfDialogOpen<T>(T dialog, Action<T> update) where T : class
    {
        if (dialog != null)
            update(dialog);
    }
}

internal static class HskCeUiCommit
{
    internal static bool SendAttack(bool shouldSync, bool valid, Action send, ref bool result)
    {
        if (!shouldSync)
            return true;
        result = valid;
        if (valid)
            send();
        return false;
    }

    internal static void Commit<T>(T before, T after, Func<T, T, bool> equal, Action<T> restore, Action<T> send)
    {
        if (equal(before, after))
            return;
        restore(before);
        send(after);
    }

    internal static bool ReadEquipmentStat(bool multiplayer, Func<float> readLive, ref float result)
    {
        if (!multiplayer)
            return true;
        result = readLive();
        return false;
    }

    internal static T TurretOwner<T>(T parent, T caster, Func<T, bool> isTurret) where T : class =>
        isTurret(parent) ? parent : isTurret(caster) ? caster : null;

    internal static bool MatchesSlot<T>(int index, int count, T platform, T expected) where T : class =>
        index >= 0 && index < count && ReferenceEquals(platform, expected);

    internal static bool ShouldSyncSlotClear(bool shouldSync, int option) => shouldSync && option == 1;
}
