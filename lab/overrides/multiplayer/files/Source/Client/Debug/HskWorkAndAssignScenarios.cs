using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareWorkTab()
        {
            var extensions = AccessTools.TypeByName("WorkTab.Pawn_Extensions");
            if (extensions == null) return Prepared.Skip("work-tab-unavailable");
            var manager = AccessTools.TypeByName("WorkTab.PriorityManager");
            var commands = HskWorkTabCommands.Resolve(extensions, manager).ToArray();
            var pawn = OrderFixture("ce-orders-worker") as Pawn;
            if (pawn == null) return Prepared.Skip("no-work-tab-pawn");
            var work = WorkTypeDefOf.Doctor;
            var giver = DefDatabase<WorkGiverDef>.AllDefsListForReading
                .Where(def => def.workType != null && def.workType != work && !pawn.WorkTypeIsDisabled(def.workType))
                .OrderBy(def => def.defName, StringComparer.Ordinal).FirstOrDefault();
            if (giver == null) return Prepared.Skip("no-work-tab-giver");

            var readType = AccessTools.DeclaredMethod(extensions, "GetPriority",
                new[] { typeof(Pawn), typeof(WorkTypeDef), typeof(int) });
            var readGiver = AccessTools.DeclaredMethod(extensions, "GetPriority",
                new[] { typeof(Pawn), typeof(WorkGiverDef), typeof(int) });
            const int hour = 9;
            string Read() => $"{Find.PlaySettings.useWorkPriorities}:" +
                $"{readType.Invoke(null, new object[] { pawn, work, hour })}/" +
                $"{readType.Invoke(null, new object[] { pawn, work, hour + 1 })}:" +
                $"{readGiver.Invoke(null, new object[] { pawn, giver, hour })}/" +
                $"{readGiver.Invoke(null, new object[] { pawn, giver, hour + 1 })}";
            var steps = new Queue<Step>();
            void Edit(int player, int command, string expected, params object[] args) =>
                steps.Enqueue(InvokeStep(player, null, commands[command], () => args, Read, expected));
            bool originalMode = Find.PlaySettings.useWorkPriorities;
            if (!originalMode)
                steps.Enqueue(InvokeStep(1, null, commands[4], () => new object[] { true },
                    () => Find.PlaySettings.useWorkPriorities.ToString(), "True"));
            steps.Enqueue(InvokeStep(1, null, commands[0], () => new object[] { pawn, work, 1, null },
                () => Read().Split(':')[1], "1/1"));
            Edit(0, 2, "True:1/1:2/2", pawn, giver, 2, null);
            Edit(1, 1, "True:3/1:2/2", pawn, work, 3, hour, true);
            Edit(0, 3, "True:3/1:2/1", pawn, giver, 1, hour + 1, true);
            Edit(1, 2, "True:3/1:2/0", pawn, giver, 0, new List<int> { hour + 1 });
            Edit(1, 4, "False:3/3:3/0", false);
            if (originalMode)
                Edit(0, 4, "True:3/1:2/0", true);
            return new Prepared(steps, pawn.thingIDNumber);
        }

        private Prepared PrepareExtendedPicker()
        {
            var manager = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
            if (manager == null) return Prepared.Skip("extended-loadout-unavailable");
            var pawn = fixtures.Formation[0];
            var assignments = (IDictionary)AccessTools.Field(manager, "assignedLoadoutsMulti").GetValue(null);
            var combined = assignments[pawn];
            var personal = Property(combined, "PersonalLoadout");
            var weapon = fixtures.Rifle.def;
            var ammo = OrderFixture("ce-order-give-ammo")?.def;
            if (ammo == null) return Prepared.Skip("no-rifle-ammunition");

            var generic = ((IEnumerable)AccessTools.Property(typeof(DefDatabase<>).MakeGenericType(Ce("LoadoutGenericDef")),
                "AllDefsListForReading").GetValue(null)).Cast<Def>().OrderBy(def => def.defName, StringComparer.Ordinal).First();
            string Slots(object slots) => string.Join(",", ((IList)slots).Cast<object>().Select(slot =>
                $"{((Def)Field(slot, "_def")).defName}*{Property(slot, "count")}"));
            string Read() => $"{Slots(Property(personal, "OwnSlots"))}/{Slots(Property(combined, "Slots"))}";
            string Expected(string slots) => $"{slots}/{slots}";
            if (Read() != Expected("")) throw new InvalidOperationException("Expected an empty personal loadout.");

            var specific = HskExtendedLoadoutOwners.SlotAdder(false);
            var genericAdder = HskExtendedLoadoutOwners.SlotAdder(true);
            var remove = Command(Ce("Dialog_ManageLoadouts"), "RemoveSlot");
            string rifle = $"{weapon.defName}*1";
            string armed = $"{rifle},{ammo.defName}*1";
            string stocked = $"{armed},{generic.defName}*{Math.Max(1, (int)Field(generic, "defaultCount"))}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, specific, () => new[] { personal, weapon, (object)1 }, Read, Expected(rifle)),
                InvokeStep(1, null, specific, () => new[] { personal, ammo, (object)1 }, Read, Expected(armed)),
                InvokeStep(0, null, genericAdder, () => new[] { personal, generic }, Read, Expected(stocked)),
                InvokeStep(0, null, remove, () => new[] { personal, (object)2 }, Read, Expected(armed)),
                InvokeStep(0, null, remove, () => new[] { personal, (object)1 }, Read, Expected(rifle)),
                InvokeStep(0, null, remove, () => new[] { personal, (object)0 }, Read, Expected("")),
            }), pawn.thingIDNumber);
        }
    }
}
