using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> StyleCommandCases()
        {
            yield return ("mp-ideology-style-category-menu", run => run.StyleCategoryMenu());
            yield return ("mp-blueprint-shared-build-style", run => run.ChangeBlueprintStyle());
        }

        private Prepared StyleCategoryMenu()
        {
            if (!ModsConfig.IdeologyActive || Faction.OfPlayer.ideos?.PrimaryIdeo is not { } ideology)
                return Prepared.Skip("no-player-ideology");
            var selected = Find.IdeoManager.selectedStyleCategories;
            var initial = selected.ToArray();
            var available = DefDatabase<StyleCategoryDef>.AllDefsListForReading.Where(def => !initial.Contains(def)).Take(2).ToArray();
            bool hasSelection = initial.Length > 0;
            if (available.Length < (hasSelection ? 1 : 2)) return Prepared.Skip("too-few-style-categories");
            var dialog = new Dialog_StyleSelection();
            var remove = RegisteredLambda(typeof(Dialog_StyleSelection), nameof(Dialog_StyleSelection.DoWindowContents), 0);
            var replace = RegisteredLambda(typeof(Dialog_StyleSelection), nameof(Dialog_StyleSelection.DoWindowContents), 1);
            var add = RegisteredLambda(typeof(Dialog_StyleSelection), nameof(Dialog_StyleSelection.DoWindowContents), 2);
            var outer = AccessTools.Field(replace.DeclaringType, "CS$<>8__locals1");

            object StyleTarget(Type type, StyleCategoryDef category) => CallbackTarget(type, ("cat", category), ("<>4__this", dialog));
            object ReplaceTarget(StyleCategoryDef old, StyleCategoryDef next) => CallbackTarget(replace.DeclaringType,
                ("category", next), (outer.Name, StyleTarget(outer.FieldType, old)));
            Step Change(int actor, MethodInfo method, Func<object> target, IEnumerable<StyleCategoryDef> expected) =>
                new(players[actor], null, method, () => () => method.Invoke(target(), Array.Empty<object>()),
                    () => string.Join(",", selected.Select(def => def.defName)), string.Join(",", expected.Select(def => def.defName)),
                    TargetMatches: value => value?.GetType() == method.DeclaringType);

            colonyCleanup.Add((() => !selected.SequenceEqual(initial), () =>
            {
                selected.Clear();
                selected.AddRange(initial);
                ideology.style.ResetStylesForThingDef();
                ideology.RecachePossibleBuildables();
                foreach (var category in DefDatabase<DesignationCategoryDef>.AllDefsListForReading) category.DirtyCache();
            }));

            var steps = new Queue<Step>();
            var previous = hasSelection ? initial.Last() : available[0];
            var replacement = hasSelection ? available[0] : available[1];
            var prefix = hasSelection ? initial.Take(initial.Length - 1) : initial;
            if (!hasSelection) steps.Enqueue(Change(1, add, () => StyleTarget(add.DeclaringType, previous), new[] { previous }));
            steps.Enqueue(Change(0, replace, () => ReplaceTarget(previous, replacement), prefix.Append(replacement)));
            steps.Enqueue(Change(1, remove, () => StyleTarget(remove.DeclaringType, replacement), prefix));
            if (hasSelection) steps.Enqueue(Change(0, add, () => StyleTarget(add.DeclaringType, previous), initial));
            return new Prepared(steps, -1);
        }

        private Prepared ChangeBlueprintStyle()
        {
            if (AdvancedFixture("style-first") is not Blueprint_Build { Spawned: true } first ||
                AdvancedFixture("style-second") is not Blueprint_Build { Spawned: true } second ||
                AdvancedFixture("style-control") is not Blueprint_Build { Spawned: true } control ||
                HskCommandFixtures.StyledBlueprintDefinition() is not { } style || style.ThingDef != first.def.entityDefToBuild)
                return Prepared.Skip("no-three-stylable-blueprints");
            var method = Command(typeof(Blueprint_Build), "ChangeStyleOfAllSelected");
            var unchanged = control.StyleDef;
            Step Change(int actor, ThingStyleDef definition) => new(players[actor], first, method, () => () =>
                UsingSelection(new object[] { first, second }, () => method.Invoke(first, new object[] { style.ThingDef, definition })),
                () => (first.StyleDef == definition && second.StyleDef == definition && first.styleOverridden && second.styleOverridden &&
                    control.StyleDef == unchanged && !control.styleOverridden).ToString(), "True");
            return new Prepared(new Queue<Step>(new[] { Change(1, style.StyleDef), Change(0, null) }), first.thingIDNumber);
        }
    }
}
