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
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> ColonySettingCases()
        {
            yield return ("mp-pawn-medical-care", run => run.PawnSetting(SyncFields.SyncMedCare,
                Alternate(MedicalCareCategory.NoMeds, MedicalCareCategory.HerbalOrWorse)));
            yield return ("mp-pawn-self-tend", run => run.PawnSetting(SyncFields.SyncSelfTend, Toggle));
            yield return ("mp-pawn-hostility-response", run => run.PawnSetting(SyncFields.SyncHostilityResponse,
                Alternate(HostilityResponseMode.Flee, HostilityResponseMode.Attack)));
            yield return ("mp-pawn-follow-drafted", run => run.PawnSetting(SyncFields.SyncFollowDrafted, Toggle));
            yield return ("mp-pawn-follow-fieldwork", run => run.PawnSetting(SyncFields.SyncFollowFieldwork, Toggle));
            yield return ("mp-pawn-slave-interaction", run => run.SlaveInteractionSetting());
            yield return ("mp-pawn-conversion-ideo", run => run.ConversionSetting());
            yield return ("mp-pawn-allow-caravan-carry", run => run.PawnSetting(SyncFields.SyncBeCarried, Toggle));
            yield return ("mp-pawn-psychic-entropy-limit", run => run.PsychicSetting(SyncFields.SyncPsychicEntropyLimit, Toggle));
            yield return ("mp-pawn-target-psyfocus", run => run.PsychicSetting(SyncFields.SyncPsychicEntropyTargetFocus,
                Alternate(0.75f, 0.25f)));
            yield return ("mp-pawn-awaiting-execution", run => run.Prisoner is { } pawn
                ? run.WatchedSetting(SyncFields.SyncGuiltAwaitingExecution, pawn, Toggle, pawn.thingIDNumber)
                : Prepared.Skip("no-colony-prisoner-fixture"));

            yield return ("mp-quest-dismissed", run => run.QuestDismissed());
            yield return ("mp-rewards-royal-favor", run => run.RewardSetting(SyncFields.SyncFactionAcceptRoyalFavor));
            yield return ("mp-rewards-goodwill", run => run.RewardSetting(SyncFields.SyncFactionAcceptGoodwill));

            foreach (var test in BillSettingCases(false)) yield return test;
        }

        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> BillSettingCases(bool paired)
        {
            yield return ("mp-bill-paused", run => run.BillSetting(SyncFields.SyncBillPaused, Toggle, paired));
            yield return ("mp-bill-suspended", run => run.BillSetting(SyncFields.SyncBillSuspended, Toggle, paired));
            yield return ("mp-bill-ingredient-radius", run => run.BillSetting(SyncFields.SyncIngredientSearchRadius, Alternate(25f, 40f), paired));
            yield return ("mp-bill-skill-range", run => run.BillSetting(SyncFields.SyncBillSkillRange,
                Alternate(new IntRange(4, 16), new IntRange(6, 14)), paired));
            yield return ("mp-bill-hit-point-range", run => run.BillSetting(SyncFields.SyncBillIncludeHpRange,
                Alternate(new FloatRange(0.25f, 0.75f), new FloatRange(0.5f, 0.875f)), paired));
            yield return ("mp-bill-quality-range", run => run.BillSetting(SyncFields.SyncBillIncludeQualityRange,
                Alternate(new QualityRange(QualityCategory.Normal, QualityCategory.Excellent),
                    new QualityRange(QualityCategory.Good, QualityCategory.Masterwork)), paired));
            yield return ("mp-bill-pawn-restriction", run => run.ColonyPawn is { Spawned: true } pawn
                ? run.BillSetting(SyncFields.SyncBillPawnRestriction, Alternate<Pawn>(pawn, null), paired)
                : Prepared.Skip("no-colony-pawn-fixture"));
            yield return ("mp-bill-slaves-only", run => run.BillSetting(SyncFields.SyncBillSlavesOnly, Toggle, paired));
            yield return ("mp-bill-mechs-only", run => run.BillSetting(SyncFields.SyncBillMechsOnly, Toggle, paired));
            yield return ("mp-bill-non-mechs-only", run => run.BillSetting(SyncFields.SyncBillNonMechsOnly, Toggle, paired));
            yield return ("mp-bill-repeat-mode", run => run.BillSetting("repeatMode",
                Alternate(BillRepeatModeDefOf.TargetCount, BillRepeatModeDefOf.RepeatCount), paired));
            yield return ("mp-bill-repeat-count", run => run.BillSetting("repeatCount", Alternate(4, 8), paired));
            yield return ("mp-bill-target-count", run => run.BillSetting("targetCount", Alternate(25, 35), paired));
            yield return ("mp-bill-pause-when-satisfied", run => run.BillSetting("pauseWhenSatisfied", Toggle, paired));
            yield return ("mp-bill-unpause-threshold", run => run.BillSetting("unpauseWhenYouHave", Alternate(3, 6), paired));
            yield return ("mp-bill-include-equipped", run => run.BillSetting("includeEquipped", Toggle, paired));
            yield return ("mp-bill-include-tainted", run => run.BillSetting("includeTainted", Toggle, paired));
            yield return ("mp-bill-limit-to-allowed-stuff", run => run.BillSetting("limitToAllowedStuff", Toggle, paired));
        }

        private static object Toggle(object value) => !(bool)value;

        private static Func<object, object> Alternate<T>(T preferred, T fallback) =>
            value => Equals(value, preferred) ? fallback : preferred;

        private const string SettingsPrisoner = "mp-colony-prisoner";
        private const string SettingsSlave = "mp-colony-slave";

        private Pawn Prisoner =>
            OrderFixture(SettingsPrisoner) is Pawn { Spawned: true, IsPrisonerOfColony: true } pawn ? pawn : null;

        private IEnumerable<Pawn> SpawnedSettingGuests()
        {
            if (OrderFixture(SettingsPrisoner) is Pawn { Spawned: true } prisoner) yield return prisoner;
            if (OrderFixture(SettingsSlave) is Pawn { Spawned: true } slave) yield return slave;
        }

        private Prepared PawnSetting(ISyncField field, Func<object, object> change) =>
            ColonyPawn is { Spawned: true, playerSettings: not null } pawn
                ? WatchedSetting(field, pawn, change, pawn.thingIDNumber)
                : Prepared.Skip("no-colony-pawn-fixture");

        private Prepared PsychicSetting(ISyncField field, Func<object, object> change) =>
            ModsConfig.RoyaltyActive && ColonyPawn is { psychicEntropy: not null } pawn
                ? WatchedSetting(field, pawn, change, pawn.thingIDNumber)
                : Prepared.Skip("no-psychic-entropy-tracker");

        private Prepared SlaveInteractionSetting()
        {
            if (OrderFixture(SettingsSlave) is not Pawn { Spawned: true, IsSlaveOfColony: true } pawn ||
                DefDatabase<SlaveInteractionModeDef>.GetNamedSilentFail("NoInteraction") is not { } noInteraction ||
                DefDatabase<SlaveInteractionModeDef>.GetNamedSilentFail("Suppress") is not { } suppress)
                return Prepared.Skip("no-slave-interaction-fixture");
            return WatchedSetting(SyncFields.SyncSlaveInteractionMode, pawn, Alternate(noInteraction, suppress), pawn.thingIDNumber);
        }

        private Prepared ConversionSetting()
        {
            if (!ModsConfig.IdeologyActive || Prisoner is not { } pawn || Faction.OfPlayer.ideos.PrimaryIdeo is not { } ideology)
                return Prepared.Skip("no-prisoner-conversion-fixture");
            return WatchedSetting(SyncFields.SyncIdeoForConversion, pawn, Alternate<Ideo>(ideology, null), pawn.thingIDNumber);
        }

        private Prepared RewardSetting(ISyncField field)
        {
            var faction = Find.FactionManager.AllFactionsVisible.Where(candidate => !candidate.IsPlayer && !candidate.defeated)
                .OrderBy(candidate => candidate.loadID).FirstOrDefault();
            return faction != null ? WatchedSetting(field, faction, Toggle, faction.loadID) : Prepared.Skip("no-faction-for-reward-setting");
        }

        private Prepared QuestDismissed()
        {
            if (fixtures.ScenarioQuest != null)
                return Prepared.Skip("quest-fixture-already-present");
            var field = (SyncField)SyncFields.SyncQuestDismissed;
            Quest created = null;
            colonyCleanup.Add((() => created != null && Find.QuestManager.Contains(created),
                () => SetWorldFixture(fixtures, map, SessionFixtureAction.RemoveQuest)));
            return new Prepared(new Queue<Step>(new[]
            {
                SessionFixtureStep(SessionFixtureAction.CreateQuest, () =>
                {
                    created = fixtures.ScenarioQuest;
                    return (created != null && Find.QuestManager.Contains(created) && !created.dismissed).ToString();
                }, "True"),
                WatchedSettingStep(1, field, () => created, true),
                WatchedSettingStep(0, field, () => created, false),
                SessionFixtureStep(SessionFixtureAction.RemoveQuest,
                    () => (!Find.QuestManager.Contains(created) && fixtures.ScenarioQuest == null).ToString(), "True"),
            }), -1);
        }

        private Prepared BillSetting(string member, Func<object, object> change, bool paired)
        {
            var handler = SyncFields.SyncBillProduction.Concat(SyncFields.SyncBillIncludeCriteria)
                .Single(field => field.memberPath.EndsWith("/" + member, StringComparison.Ordinal));
            return BillSetting(handler, change, paired);
        }

        private Prepared BillSetting(ISyncField field, Func<object, object> change, bool paired)
        {
            if (OrderFixture("mp-colony-bill-settings") is not Building_WorkTable { Spawned: true } table ||
                table.BillStack.Bills.SingleOrDefault() is not Bill_Production bill)
                return Prepared.Skip("no-production-settings-bill");
            if (!paired) return WatchedSetting(field, bill, change, bill.loadID);
            if (OrderFixture("mp-colony-bill-isolation") is not Building_WorkTable { Spawned: true } isolation ||
                isolation.BillStack.Bills.Count != 2 || isolation.BillStack.Bills[0] is not Bill_Production first ||
                isolation.BillStack.Bills[1] is not Bill_Production second)
                return Prepared.Skip("no-two-bills-and-control-worktable");
            var handler = (SyncField)field;
            object Control() => MpReflection.GetValue(bill, handler.memberPath, null);
            object original = Control();
            colonyCleanup.Add((() => !Equals(Control(), original), () => MpReflection.SetValue(bill, handler.memberPath, original, null)));
            return SettingsAcrossTwoTargets(field, first, second, change, first.loadID,
                controlUnchanged: () => Equals(Control(), original));
        }

        private Prepared WatchedSetting(ISyncField registration, object target, Func<object, object> change, int targetId,
            int? index = null, int? otherIndex = null, Action afterCleanup = null)
        {
            var field = (SyncField)registration;
            object Read(int? row) => MpReflection.GetValue(target, field.memberPath, row);
            object original = Read(index);
            object changed = change(original);
            object other = otherIndex.HasValue ? Read(otherIndex) : null;
            bool OtherUnchanged() => !otherIndex.HasValue || Equals(Read(otherIndex), other);
            colonyCleanup.Add((() => !Equals(Read(index), original) || !OtherUnchanged(), () =>
            {
                MpReflection.SetValue(target, field.memberPath, original, index);
                if (!OtherUnchanged())
                    MpReflection.SetValue(target, field.memberPath, other, otherIndex);
                afterCleanup?.Invoke();
            }));
            return new Prepared(new Queue<Step>(new[]
            {
                WatchedSettingStep(1, field, () => target, changed, index, OtherUnchanged),
                WatchedSettingStep(0, field, () => target, original, index, OtherUnchanged),
            }), targetId);
        }

        private Step WatchedSettingStep(int actor, SyncField field, Func<object> target, object value,
            int? index = null, Func<bool> verifyOther = null)
        {
            MemberInfo member = null;
            Type owner = field.targetType;
            foreach (string segment in field.memberPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).Skip(1))
            {
                if (segment == "[]")
                {
                    owner = owner.IsArray ? owner.GetElementType() : owner.GetGenericArguments().Single();
                    continue;
                }
                member = (MemberInfo)AccessTools.Field(owner, segment) ?? AccessTools.Property(owner, segment)
                    ?? throw new MissingMemberException(owner.FullName, segment);
                owner = member is FieldInfo part ? part.FieldType : ((PropertyInfo)member).PropertyType;
            }

            object Read(object instance) => MpReflection.GetValue(instance, field.memberPath, index);
            return new Step(players[actor], null, member, () => () =>
            {
                var instance = target();
                object before = Read(instance);
                SyncFieldUtil.FieldWatchPrefix();
                try
                {
                    field.Watch(instance, index);
                    MpReflection.SetValue(instance, field.memberPath, value, index);
                }
                finally
                {
                    SyncFieldUtil.FieldWatchPostfix();
                }
                if (!Equals(Read(instance), before))
                    throw new InvalidOperationException($"The local edit was not rolled back before replay: {field.memberPath}");
            }, () => (Equals(Read(target()), value) && verifyOther?.Invoke() != false).ToString(), "True",
                TargetMatches: actual => ReferenceEquals(actual, target()), FieldHandler: field);
        }
    }
}
