using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskWorkTabCommands
{
    internal static IEnumerable<MethodInfo> Resolve(Type pawnExtensions, Type priorityManager)
    {
        if (pawnExtensions == null)
            yield break;

        foreach (var work in new[] { typeof(WorkTypeDef), typeof(WorkGiverDef) })
        {
            yield return Required(pawnExtensions, "SetPriority", typeof(Pawn), work, typeof(int), typeof(List<int>));
            yield return Required(pawnExtensions, "SetPriority", typeof(Pawn), work, typeof(int), typeof(int), typeof(bool));
        }
        yield return Required(priorityManager, "set_ShowPriorities", typeof(bool));
    }

    // This menu assigns live trackers from peer-local files. Ordinary priority edits use synced values.
    internal static MethodInfo LocalPresetMenu(Type favourites) => Required(favourites, "FavouriteFloatMenuFor", typeof(Pawn));

    private static MethodInfo Required(Type type, string name, params Type[] signature) =>
        (type == null ? null : AccessTools.DeclaredMethod(type, name, signature)) is { IsStatic: true } method
            ? method
            : throw new MissingMethodException(type?.FullName, name);
}
