using System;
using System.Linq;
using System.Reflection;

namespace Multiplayer.Client.Patches;

internal static class HskModCommandResolver
{
    internal static MethodInfo[] FindInstanceCommands(Assembly assembly, string prefix, (string Type, string Name)[] names)
    {
        var methods = names.Select(entry => assembly?.GetType(prefix + entry.Type)
            ?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .SingleOrDefault(method => method.Name == entry.Name && method.ReturnType == typeof(void))).ToArray();
        return methods.Any(method => method == null) ? null : methods;
    }
}
