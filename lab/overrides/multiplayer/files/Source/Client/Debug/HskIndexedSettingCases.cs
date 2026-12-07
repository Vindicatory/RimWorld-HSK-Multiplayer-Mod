using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> IndexedAndDlcSettingCases()
        {
            foreach (var scenario in IndexedSettingCases(false))
                yield return scenario;
            foreach (var scenario in DlcSettingCases())
                yield return scenario;
        }

        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> IndexedSettingCases(bool paired)
        {
            yield return ("mp-drug-policy-addiction", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.allowedForAddiction), Toggle, paired));
            yield return ("mp-drug-policy-recreation", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.allowedForJoy), Toggle, paired));
            yield return ("mp-drug-policy-schedule", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.allowScheduled), Toggle, paired));
            yield return ("mp-drug-policy-inventory", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.takeToInventory), Alternate(2, 1), paired));
            yield return ("mp-drug-policy-frequency", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.daysFrequency), Alternate(2f, 3f), paired));
            yield return ("mp-drug-policy-mood", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.onlyIfMoodBelow), Alternate(0.5f, 0.75f), paired));
            yield return ("mp-drug-policy-joy", run => run.DrugEntrySetting(nameof(DrugPolicyEntry.onlyIfJoyBelow), Alternate(0.5f, 0.75f), paired));

            yield return ("mp-auto-slaughter-total", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.maxTotal), Alternate(12, 16), paired));
            yield return ("mp-auto-slaughter-males", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.maxMales), Alternate(3, 4), paired));
            yield return ("mp-auto-slaughter-young-males", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.maxMalesYoung), Alternate(5, 6), paired));
            yield return ("mp-auto-slaughter-females", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.maxFemales), Alternate(3, 4), paired));
            yield return ("mp-auto-slaughter-young-females", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.maxFemalesYoung), Alternate(5, 6), paired));
            yield return ("mp-auto-slaughter-pregnancy", run => run.SlaughterSetting(nameof(AutoSlaughterConfig.allowSlaughterPregnant), Toggle, paired));
        }

        private Prepared DrugEntrySetting(string member, Func<object, object> change, bool paired)
        {
            if (ColonyPawn?.drugs?.CurrentPolicy is not { Count: >= 2 } policy)
                return Prepared.Skip("no-drug-policy-with-two-entries");
            var rows = Enumerable.Range(0, policy.Count).Where(i => policy[i].drug != null)
                .OrderBy(i => policy[i].drug.defName, StringComparer.Ordinal).Take(paired ? 2 : 1).ToArray();
            if (rows.Length < (paired ? 2 : 1)) return Prepared.Skip("no-matching-drug-policy-entries");
            var field = SyncFields.SyncDrugPolicyEntry.Concat(SyncFields.SyncDrugPolicyEntryBuffered)
                .Single(handler => handler.memberPath.EndsWith("/" + member, StringComparison.Ordinal));
            return paired
                ? SettingsAcrossTwoTargets(field, policy, policy, change, ColonyPawn.thingIDNumber, rows[0], rows[1])
                : WatchedSetting(field, policy, change, ColonyPawn.thingIDNumber, rows[0], rows[0] == 0 ? 1 : 0);
        }

        private Prepared SlaughterSetting(string member, Func<object, object> change, bool paired)
        {
            var manager = map.autoSlaughterManager;
            if (manager?.configs is not { Count: >= 2 } configs)
                return Prepared.Skip("no-auto-slaughter-configs");
            var occupiedSpecies = map.mapPawns.SpawnedColonyAnimals.Select(animal => animal.def).ToHashSet();
            var unused = configs.Where(candidate => candidate.animal != null && !occupiedSpecies.Contains(candidate.animal))
                .OrderBy(candidate => candidate.animal.defName, StringComparer.Ordinal).Take(paired ? 2 : 1).ToArray();
            if (unused.Length < (paired ? 2 : 1)) return Prepared.Skip("no-unused-auto-slaughter-species");
            int row = configs.IndexOf(unused[0]);
            var field = SyncFields.SyncAutoSlaughter.Single(handler => handler.memberPath.EndsWith("/" + member, StringComparison.Ordinal));
            return paired
                ? SettingsAcrossTwoTargets(field, manager, manager, change, map.uniqueID, row, configs.IndexOf(unused[1]), manager.Notify_ConfigChanged)
                : WatchedSetting(field, manager, change, map.uniqueID, row, row == 0 ? 1 : 0, manager.Notify_ConfigChanged);
        }
    }
}
