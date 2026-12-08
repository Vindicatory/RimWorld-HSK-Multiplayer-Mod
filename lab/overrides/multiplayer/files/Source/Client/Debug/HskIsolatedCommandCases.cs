using System;
using System.Collections.Generic;
using System.Linq;
using Multiplayer.API;
using Multiplayer.Client.Persistent;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
    private static void RestoreScenarioScope(string name)
    {
        if (Multiplayer.ExecutingCmds && HskFullQuicktest.Active && current?.ActiveCaseName == name)
            current.RestoreScope();
    }

    private sealed partial class Run
    {
        private static readonly Dictionary<string, string> isolationGroups = ChoiceLetterCases()
            .Select(test => (test.Name, Group: "choice-letters"))
            .Concat(IdeologyRitualCommandCases().Select(test => (test.Name, Group: "ideology-rituals")))
            .Concat(PawnOrderCases().Concat(PawnTreatmentCases()).Select(test => (test.Name, Group: "pawn-orders-and-treatment")))
            .Concat(new[] { ("mp-trade-deal-controls", "orbital-trade"), ("mp-trade-execute", "orbital-trade"),
                ("mp-mech-assign-control-group", "mech-control-group"), ("mp-target-monolith-investigate", "monolith-investigation") }
                .Select(test => (Name: test.Item1, Group: test.Item2)))
            .ToDictionary(test => test.Name, test => test.Group);

        private readonly HashSet<string> failedIsolationGroups = new();
        private int firstCaseCleanup;
        private (string Status, string Details)? outcomeBeforeCleanup;
        private List<string> scopeErrors;

        private void CompleteCase(string status, string details)
        {
            if (fixtures == null || sessionsBeforeCase == null || !isolationGroups.ContainsKey(ActiveCaseName) ||
                status == "SKIP" && prepared?.Reason != null && colonyCleanup.Count == firstCaseCleanup)
            {
                FinishCase(status, details);
                return;
            }

            outcomeBeforeCleanup = (status, details);
            var name = ActiveCaseName;
            var entry = Command(typeof(HskCommandScenarios), nameof(RestoreScenarioScope));
            StartStep(InvokeStep(0, null, entry, () => new object[] { name },
                () => (scopeErrors?.Count == 0).ToString(), "True"));
        }

        internal void RestoreScope()
        {
            if (outcomeBeforeCleanup == null || scopeErrors != null || sessionsBeforeCase == null ||
                Multiplayer.MapContext != map)
                return;

            scopeErrors = HskScenarioIsolation.Restore(colonyCleanup, firstCaseCleanup);
            foreach (var manager in SessionManagers())
            {
                foreach (var session in HskScenarioIsolation.AddedSince(manager.AllSessions, sessionsBeforeCase).ToArray())
                {
                    try
                    {
                        CloseSession(manager, session);
                    }
                    catch (Exception error)
                    {
                        scopeErrors.Add($"{session.GetType().Name}:{error.GetType().Name}");
                    }
                }
                foreach (var session in HskScenarioIsolation.AddedSince(manager.AllSessions, sessionsBeforeCase))
                {
                    leakedSessions.Add(session);
                    scopeErrors.Add($"{session.GetType().Name}:still-open");
                }
            }
        }

        private void FinishScope(bool restored, string failure)
        {
            var outcome = outcomeBeforeCleanup.Value;
            outcomeBeforeCleanup = null;
            if (restored)
            {
                for (int index = firstCaseCleanup; index < colonyCleanup.Count; index++)
                    colonyCleanupOwners.Remove(index);
                colonyCleanup.RemoveRange(firstCaseCleanup, colonyCleanup.Count - firstCaseCleanup);
                FinishCase(outcome.Status, $"{outcome.Details}|isolation=restored");
            }
            else
            {
                var group = isolationGroups[ActiveCaseName];
                failedIsolationGroups.Add(group);
                string errors = scopeErrors is { Count: > 0 } ? string.Join(",", scopeErrors) : failure;
                FinishCase("FAIL", $"isolation-cleanup:{group}|{errors}|scenario={outcome.Status}:{outcome.Details}");
            }
            scopeErrors = null;
        }
    }
}
