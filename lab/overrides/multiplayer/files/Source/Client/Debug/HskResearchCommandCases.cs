using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.API;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static Def[] Projects(Type bench)
        {
            var type = bench.Assembly.GetType("Rimatomics.RimatomicResearchDef", true);
            var db = typeof(DefDatabase<>).MakeGenericType(type);
            return ((IEnumerable)AccessTools.Property(db, "AllDefsListForReading").GetValue(null)).Cast<Def>()
                .OrderBy(d => d.defName, StringComparer.Ordinal).ToArray();
        }

        private Prepared ProjectSteps() => WithFixture(Bench, (type, building, target) =>
        {
            var result = new Queue<Step>();
            var research = Field(target, "Research");
            var progress = (IDictionary)Field(research, "StepProgress");
            var completed = (IDictionary)Field(research, "StepCompleted");
            var bought = (IDictionary)Field(research, "Purchased");
            var project = Projects(type).FirstOrDefault(p => !Equals(bought[p], true) &&
                ((IList)Field(p, "Steps")).Cast<Def>().Any(d => (float)Field(d, "PointCost") > 0) &&
                ((IList)Field(p, "Steps")).Cast<Def>().All(d => !Equals(completed[d], true)));
            if (project == null) return result;
            var members = ((IList)Field(project, "Steps")).Cast<Def>().ToArray();
            var first = members.First(d => (float)Field(d, "PointCost") > 0);
            string State() => string.Join(",", members.Select(d => $"{Number(Convert.ToSingle(progress[d]))}/{Equals(completed[d], true)}"));
            string Expected(bool done) => string.Join(",", members.Select(d =>
                $"{Number(done ? (float)Field(d, "PointCost") : 0)}/{done}"));
            void Send(string name, object obj, object arg, Func<string> read, string expected) =>
                result.Enqueue(InvokeStep((result.Count + 1) % 2, obj, Command(type, name), () => new[] { arg }, read, expected));
            Send("Purchase", null, project, () => Equals(bought[project], true).ToString(), "True");
            Send("SetProject", target, project, () => (Field(target, "currentProj") as Def)?.defName, project.defName);
            Send("FinStep", null, first, () => Number(Convert.ToSingle(progress[first])), Number((float)Field(first, "PointCost")));
            Send("ResetStep", null, first, () => $"{Number(Convert.ToSingle(progress[first]))}/{Equals(completed[first], true)}", "0/False");
            Send("DebugFinish", null, project, () => State() + "/" + (Field(target, "currentProj") == null), Expected(true) + "/True");
            Send("ResetProj", null, project, State, Expected(false));
            return result;
        });

        private int Silver() => TradeUtility.AllLaunchableThingsForTrade(map).Where(t => t.def == ThingDefOf.Silver)
            .Sum(t => t.stackCount);

        private Prepared BuyProject() => WithFixture(Bench, (type, building, target) =>
        {
            var result = new Queue<Step>();
            var bought = (IDictionary)Field(Field(target, "Research"), "Purchased");
            int silver = Silver();
            var project = Projects(type).OrderBy(p => (int)Field(p, "price")).FirstOrDefault(p => !Equals(bought[p], true) &&
                (int)Field(p, "price") > 0 && (int)Field(p, "price") <= silver);
            if (project == null) return result;
            result.Enqueue(InvokeStep(1, null, Command(type, "BuyProject"), () => new object[] { map.uniqueID, project },
                () => $"{Silver()}/{Equals(bought[project], true)}", $"{silver - (int)Field(project, "price")}/True"));
            return result;
        });

        // Both consoles share the same world timers. Isolate each transaction on the full-suite map.
        [SyncMethod(SyncContext.CurrentMap, debugOnly = true)]
        private static void SetFixtureTimers(Building station, int arrival, int cooldown)
        {
            if (!Multiplayer.ExecutingCmds || current?.fixtures == null || current.map != station?.Map ||
                !current.fixtures.SwitchBuildings.ContainsValue(station)) return;
            var research = AccessTools.Method(AccessTools.TypeByName("Rimatomics.DubUtils"), "GetResearch").Invoke(null, null);
            AccessTools.Field(research.GetType(), "TicksToShipArrive").SetValue(research, arrival);
            AccessTools.Field(research.GetType(), "TraderCooldown").SetValue(research, cooldown);
        }

        private Prepared TradeRequest(string name) => WithFixture(name, (type, building, target) =>
        {
            var result = new Queue<Step>();
            var research = AccessTools.Method(type.Assembly.GetType("Rimatomics.DubUtils"), "GetResearch").Invoke(null, null);
            int price = (int)AccessTools.Field(research.GetType(), "SilverForShip").GetValue(null);
            int silver = Silver();
            if (silver < price) return result;
            int Arrival() => (int)Field(research, "TicksToShipArrive");
            int Cooldown() => (int)Field(research, "TraderCooldown");
            int oldArrival = Arrival(), oldCooldown = Cooldown();
            var existingDialogs = Find.WindowStack.Windows.OfType<Dialog_NodeTree>().ToHashSet();
            string Receipt()
            {
                foreach (var dialog in Find.WindowStack.Windows.OfType<Dialog_NodeTree>().Where(d => !existingDialogs.Contains(d)).ToArray())
                    OnMainThread.Enqueue(() => dialog.Close(false));
                return $"{Silver()}/{Arrival()}/{Cooldown() > 0}";
            }
            void Seed(int arrival, int cooldown) => result.Enqueue(InvokeStep(0, null, Command(typeof(Run), nameof(SetFixtureTimers)),
                () => new object[] { building, arrival, cooldown }, () => $"{Arrival()}/{Cooldown()}", $"{arrival}/{cooldown}"));
            Seed(0, 0);
            result.Enqueue(InvokeStep(1, target, Command(type, "TradeShipReq"), () => Array.Empty<object>(),
                Receipt, $"{silver - price}/120000/True"));
            result.Enqueue(InvokeStep(0, target, Command(type, "forceship"), () => Array.Empty<object>(), () => Arrival().ToString(), "1"));
            result.Enqueue(InvokeStep(1, target, Command(type, "endcooldown"), () => Array.Empty<object>(), () => Cooldown().ToString(), "1"));
            Seed(oldArrival, oldCooldown);
            return result;
        });
    }
}
