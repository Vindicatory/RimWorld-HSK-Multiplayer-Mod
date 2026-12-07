using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using RimWorld;

namespace MultiplayerLoader;

public static class HskRitualRoleReplay
{
    public static List<IGrouping<string, TRole>> Snapshot<TRole>(PawnRoleSelectionWidgetBase<TRole> widget)
        where TRole : class, ILordJobRole => widget.assignments.RoleGroups().ToList();

    internal static void Apply(ModuleDefinition module)
    {
        var widget = module.GetType(typeof(PawnRoleSelectionWidgetBase<>).FullName);
        var method = widget.Methods.Single(candidate => candidate.Name == "TryAssignAnyRole");
        var snapshot = new GenericInstanceMethod(module.ImportReference(typeof(HskRitualRoleReplay).GetMethod(nameof(Snapshot))));
        snapshot.GenericArguments.Add(widget.GenericParameters[0]);
        HskRitualRoleIl.ReplaceUiCache(method, snapshot);
    }
}
