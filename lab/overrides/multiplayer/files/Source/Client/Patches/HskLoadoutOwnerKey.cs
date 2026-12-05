using System;
using System.Collections;
using Verse;

namespace Multiplayer.Client.Patches;

internal static class HskLoadoutOwnerKey
{
    internal const int Personal = -2;
    internal const int Composite = -3;

    internal static (int Kind, Pawn Owner) Identify(object value, IDictionary assigned, Func<object, object> personal)
    {
        if (value != null && assigned != null)
            foreach (DictionaryEntry pair in assigned)
            {
                if (ReferenceEquals(pair.Value, value)) return (Composite, (Pawn)pair.Key);
                if (ReferenceEquals(personal(pair.Value), value)) return (Personal, (Pawn)pair.Key);
            }
        return (-1, null);
    }

    internal static object Part(int kind, object multi, Func<object, object> personal) =>
        multi == null ? null : kind == Personal ? personal(multi) : kind == Composite ? multi : null;
}
