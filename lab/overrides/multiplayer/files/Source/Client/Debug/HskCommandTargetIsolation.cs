using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> CommandTargetIsolationCases()
        {
            foreach (var test in BillSettingCases(true))
                yield return (test.Name + "-two-bills", test.Prepare);

            foreach (var test in IndexedSettingCases(true))
                yield return (test.Name + "-two-entries", test.Prepare);

            yield return ("mp-pawn-medical-care-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncMedCare,
                Alternate(MedicalCareCategory.NoMeds, MedicalCareCategory.HerbalOrWorse)));
            yield return ("mp-pawn-self-tend-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncSelfTend, Toggle));
            yield return ("mp-pawn-hostility-response-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncHostilityResponse,
                Alternate(HostilityResponseMode.Flee, HostilityResponseMode.Attack)));
            yield return ("mp-pawn-follow-drafted-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncFollowDrafted, Toggle));
            yield return ("mp-pawn-follow-fieldwork-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncFollowFieldwork, Toggle));
            yield return ("mp-pawn-allow-caravan-carry-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncBeCarried, Toggle));
            yield return ("mp-pawn-psychic-entropy-limit-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncPsychicEntropyLimit, Toggle, psychic: true));
            yield return ("mp-pawn-target-psyfocus-two-pawns", run => run.PawnSettingIsolation(SyncFields.SyncPsychicEntropyTargetFocus,
                Alternate(0.75f, 0.25f), psychic: true));
        }

        private Prepared PawnSettingIsolation(ISyncField registration, Func<object, object> change, bool psychic = false)
        {
            if (ColonyPawn is not { Spawned: true, playerSettings: not null } first ||
                fixtures.Formation.FirstOrDefault() is not { Spawned: true, playerSettings: not null } second || first == second ||
                (psychic && (!ModsConfig.RoyaltyActive || first.psychicEntropy == null || second.psychicEntropy == null)))
                return Prepared.Skip("no-two-eligible-settings-pawns");
            return SettingsAcrossTwoTargets(registration, first, second, change, first.thingIDNumber);
        }

        private Prepared SettingsAcrossTwoTargets(ISyncField registration, object first, object second,
            Func<object, object> change, int targetId, int? firstIndex = null, int? secondIndex = null,
            Action afterCleanup = null, Func<bool> controlUnchanged = null)
        {
            var field = (SyncField)registration;
            object ReadFirst() => MpReflection.GetValue(first, field.memberPath, firstIndex);
            object ReadSecond() => MpReflection.GetValue(second, field.memberPath, secondIndex);
            object firstOriginal = ReadFirst(), secondOriginal = ReadSecond();
            object firstChanged = change(firstOriginal), secondChanged = change(secondOriginal);
            if (Equals(firstOriginal, firstChanged) || Equals(secondOriginal, secondChanged))
                return Prepared.Skip("no-alternate-settings-values");
            bool FirstIs(object value) => Equals(ReadFirst(), value) && controlUnchanged?.Invoke() != false;
            bool SecondIs(object value) => Equals(ReadSecond(), value) && controlUnchanged?.Invoke() != false;
            colonyCleanup.Add((() => !Equals(ReadFirst(), firstOriginal) || !Equals(ReadSecond(), secondOriginal), () =>
            {
                if (!Equals(ReadFirst(), firstOriginal)) MpReflection.SetValue(first, field.memberPath, firstOriginal, firstIndex);
                if (!Equals(ReadSecond(), secondOriginal)) MpReflection.SetValue(second, field.memberPath, secondOriginal, secondIndex);
                afterCleanup?.Invoke();
            }));
            return new Prepared(new Queue<Step>(new[]
            {
                WatchedSettingStep(1, field, () => first, firstChanged, firstIndex, () => SecondIs(secondOriginal)),
                WatchedSettingStep(0, field, () => second, secondChanged, secondIndex, () => FirstIs(firstChanged)),
                WatchedSettingStep(0, field, () => first, firstOriginal, firstIndex, () => SecondIs(secondChanged)),
                WatchedSettingStep(1, field, () => second, secondOriginal, secondIndex, () => FirstIs(firstOriginal)),
            }), targetId);
        }
    }
}
