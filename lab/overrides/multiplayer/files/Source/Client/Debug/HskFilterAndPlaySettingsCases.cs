using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> FilterAndPlaySettingsCases()
        {
            yield return ("shared-filter-ranges", run => run.FilterRanges());
            yield return ("mp-filter-allowance", run => run.FilterAllowance());
            const string playSettings = "/Verse.Current/Game/playSettings/";
            foreach (var handler in Sync.handlers.OfType<SyncField>().Where(handler =>
                handler.targetType == null && handler.memberPath.StartsWith(playSettings, StringComparison.Ordinal) &&
                !handler.debugOnly && !handler.hostOnly))
            {
                string member = handler.memberPath.Substring(playSettings.Length);
                yield return ($"mp-play-settings-{member}", run => run.PlaySettingsField(handler, member));
            }
            yield return ("mp-caravan-planning", run => run.CaravanPlanning());
        }

        private Prepared FilterRanges()
        {
            if (fixtures.FilterStockpile is not { } stockpile) return Prepared.Skip("no-filter-stockpile");
            var context = new TabStorageWrapper(stockpile);
            var filter = context.Filter;
            var steps = new Queue<Step>();
            Add(nameof(ThingFilter.AllowedHitPointsPercents), filter.AllowedHitPointsPercents,
                new FloatRange(0.25f, 0.75f), new FloatRange(0.125f, 0.5f));
            Add(nameof(ThingFilter.AllowedQualityLevels), filter.AllowedQualityLevels,
                new QualityRange(QualityCategory.Normal, QualityCategory.Excellent),
                new QualityRange(QualityCategory.Good, QualityCategory.Masterwork));
            return new Prepared(steps, stockpile.ID);

            void Add(string name, object original, object narrowed, object alternate)
            {
                var member = AccessTools.Property(typeof(ThingFilter), name);
                var handler = Sync.handlers.OfType<SyncField>().Single(h =>
                    h.targetType == typeof(ThingFilterContext) && h.memberPath.EndsWith($"/Filter/{name}", StringComparison.Ordinal));
                var changed = Equals(original, narrowed) ? alternate : narrowed;
                string Read() => member.GetValue(filter).ToString();
                bool SameOwner(object target) => target is TabStorageWrapper owner && ReferenceEquals(owner.Storage, stockpile);
                steps.Enqueue(FieldStep(1, handler, context, member, changed, Read, SameOwner));
                steps.Enqueue(FieldStep(0, handler, context, member, original, Read, SameOwner));
            }
        }

        private Prepared FilterAllowance()
        {
            if (fixtures.FilterStockpile is not { } stockpile) return Prepared.Skip("no-filter-stockpile");
            var context = new TabStorageWrapper(stockpile);
            var filter = context.Filter;
            var steel = ThingDefOf.Steel;
            var stuff = steel.stuffProps.categories.First();
            var category = steel.thingCategories.First();
            var special = SpecialThingFilterDefOf.AllowFresh;
            var queue = new Queue<Step>();
            void Set(int actor, string method, Func<bool> read, bool expect, params object[] args) =>
                queue.Enqueue(InvokeStep(actor, null, Command(typeof(SyncThingFilters), method),
                    () => new object[] { context }.Concat(args).ToArray(), () => read().ToString(), expect.ToString()));

            Set(1, "AllowThing_Helper", () => filter.Allows(steel), true, steel, true);
            Set(0, "AllowThing_Helper", () => filter.Allows(steel), false, steel, false);
            Set(1, "AllowStuffCat_Helper", () => filter.Allows(steel), true, stuff, true);
            Set(0, "AllowStuffCat_Helper", () => filter.Allows(steel), false, stuff, false);
            Set(1, "AllowCategory_Helper", () => filter.Allows(steel), true, category, true);
            Set(0, "DisallowAll_Helper", () => filter.AllowedDefCount == 0, true);
            bool previous = filter.Allows(special);
            Set(1, "AllowSpecial_Helper", () => filter.Allows(special), !previous, special, !previous);
            Set(0, "AllowAll_Helper", () => filter.Allows(steel), true);
            Set(1, "DisallowAll_Helper", () => filter.AllowedDefCount == 0, true);
            return new Prepared(queue, stockpile.ID);
        }

        private Prepared PlaySettingsField(SyncField handler, string name)
        {
            var member = AccessTools.Field(typeof(PlaySettings), name);
            if (member == null || (member.FieldType != typeof(bool) && !member.FieldType.IsEnum))
                return Prepared.Skip("unsupported-play-settings-field");
            object original = member.GetValue(Find.PlaySettings);
            object changed = original is bool toggle ? !toggle :
                Enum.GetValues(member.FieldType).Cast<object>().First(value => !Equals(value, original));
            string Read() => member.GetValue(Find.PlaySettings).ToString();
            return new Prepared(new Queue<Step>(new[]
            {
                FieldStep(1, handler, null, member, changed, Read),
                FieldStep(0, handler, null, member, original, Read),
            }), -1);
        }

        private Step FieldStep(int actor, SyncField handler, object target, MemberInfo member, object value,
            Func<string> read, Func<object, bool> matches = null) =>
            new(players[actor], target, member, () => () => handler.DoSync(target, value), read, value.ToString(),
                TargetMatches: matches, FieldHandler: handler);
    }
}
