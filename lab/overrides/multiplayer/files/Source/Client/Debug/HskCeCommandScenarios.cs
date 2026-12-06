using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Patches;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static Type Ce(string name) => turretType.Assembly.GetType("CombatExtended." + name, true);
        private static object Field(object value, string name) => AccessTools.Field(value.GetType(), name).GetValue(value);
        private static object Property(object value, string name)
        {
            var type = value.GetType();
            for (var declaring = type; declaring != null; declaring = declaring.BaseType)
                if (AccessTools.DeclaredProperty(declaring, name) is { } property)
                    return property.GetValue(value);
            throw new MissingMemberException(type.FullName, name);
        }
        private static MethodInfo Command(Type type, string name)
        {
            var method = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);
            RequireRegistration(method);
            return method;
        }

        private Prepared PrepareRifleMode(string name, string currentField, string choicesField)
        {
            var rifle = fixtures.Rifle;
            var comp = HskEquipmentSelection.Component(rifle.AllComps, modesType, rifle.def.defName);
            var command = Command(modesType, name);
            var choices = ((IList)Field(comp, choicesField)).Cast<object>().Select(choice => choice.ToString()).ToArray();
            string Read() => Field(comp, currentField).ToString();
            int start = Array.IndexOf(choices, Read());
            if (start < 0 || choices.Distinct().Count() < 2)
                throw new InvalidOperationException($"Expected switchable {name} on {rifle.def.defName}.");
            Action Control() => comp.CompGetGizmosExtra().OfType<Command_Action>()
                .SingleOrDefault(gizmo => !gizmo.Disabled && gizmo.action?.Method == command)?.action;
            var steps = Enumerable.Range(1, choices.Length).Select(i => new Step(players[i % 2], comp, command, Control,
                Read, choices[(start + i) % choices.Length]));
            return new Prepared(new Queue<Step>(steps), rifle.thingIDNumber);
        }

        private Prepared PrepareAmmoSelection()
        {
            var turret = fixtures.Turret;
            var ammo = (ThingComp)Property(turret, "CompAmmo");
            var set = Field(ammo.props, "ammoSet");
            var options = ((IList)Field(set, "ammoTypes")).Cast<object>().Select(link => (ThingDef)Field(link, "ammo")).ToArray();
            var entry = Command(Ce("Command_Reload"), "SetAmmoType");
            var original = (ThingDef)Property(ammo, "SelectedAmmo");
            string Magazine() => $"{((ThingDef)Property(ammo, "CurrentAmmo")).defName}/{Property(ammo, "CurMagCount")}";
            string initial = Magazine();
            string Read() => $"{((ThingDef)Property(ammo, "SelectedAmmo")).defName}:{Magazine()}";
            var steps = new Queue<Step>();
            foreach (var def in options.Where(def => def != original).Append(original))
            {
                var category = (Def)Field(def, "ammoClass");
                Action Control()
                {
                    var gizmo = ammo.CompGetGizmosExtra().Single(item => item.GetType() == entry.DeclaringType);
                    var menu = (List<FloatMenuOption>)AccessTools.Method(entry.DeclaringType, "BuildAmmoOptions").Invoke(gizmo, null);
                    return menu.SingleOrDefault(option => option.Label == category.LabelCap.ToString() && !option.Disabled)?.action;
                }
                steps.Enqueue(new Step(players[(steps.Count + 1) % 2], null, entry, Control, Read, $"{def.defName}:{initial}"));
            }
            if (steps.Count < 2)
                return Prepared.Skip("single-ammunition-type");
            return new Prepared(steps, turret.thingIDNumber);
        }

        private Step InvokeStep(int player, object target, MethodInfo method, Func<object[]> args,
            Func<string> read, string expected) => new(players[player], target, method,
                () => () => method.Invoke(target, args()), read, expected);

        private Prepared PrepareMeleeEquipment()
        {
            var pawn = fixtures.Formation[1];
            var knife = fixtures.Knife;
            var inventory = HskEquipmentSelection.Component(pawn.AllComps, Ce("CompInventory"), pawn.def.defName);
            var equip = Command(Ce("ITab_Inventory"), "SyncedTrySwitchToWeapon");
            var stow = Command(Ce("ITab_Inventory"), "SyncedTryTransferEquipmentToContainer");
            string Read() => $"{pawn.equipment.Primary?.thingIDNumber}:{pawn.inventory.innerContainer.Contains(knife)}";
            string equipped = $"{knife.thingIDNumber}:False";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, equip, () => new object[] { inventory, knife }, Read, equipped),
                InvokeStep(0, null, stow, () => new object[] { pawn }, Read, ":True"),
                InvokeStep(1, null, equip, () => new object[] { inventory, knife }, Read, equipped),
            }), pawn.thingIDNumber);
        }

        private Prepared PrepareMeleeTargeting()
        {
            var pawn = fixtures.Formation[1];
            if (pawn.equipment.Primary != fixtures.Knife)
                throw new InvalidOperationException("Melee targeting requires the equipped fixture knife.");
            var type = Ce("CompMeleeTargettingGizmo");
            var comp = HskEquipmentSelection.Component(pawn.AllComps, type, pawn.def.defName);
            var height = Command(type, "ChangeCurrentHeight");
            var part = Command(type, "ChangeCurrentPart");
            var steps = new Queue<Step>();
            var cycle = new[] { BodyPartHeight.Undefined, BodyPartHeight.Bottom, BodyPartHeight.Middle, BodyPartHeight.Top };
            int start = Array.IndexOf(cycle, (BodyPartHeight)Field(comp, "heightInt"));
            string Read() => $"{Field(comp, "heightInt")}/{((BodyPartDef)Field(comp, "targetBodyPart"))?.defName}";
            for (int i = 1; i <= cycle.Length; i++)
            {
                var next = cycle[(start + i) % cycle.Length];
                Action Height() => comp.CompGetGizmosExtra().OfType<Command_Action>()
                    .SingleOrDefault(g => !g.Disabled && g.action?.Method == height)?.action;
                steps.Enqueue(new Step(players[i % 2], comp, height, Height, Read, $"{next}/"));
                if (next != BodyPartHeight.Top)
                    continue;
                foreach (var selected in new[] { BodyPartDefOf.Head, null })
                {
                    Action Choose() => () =>
                    {
                        var gizmo = comp.CompGetGizmosExtra().OfType<Command_Action>()
                            .Single(g => !g.Disabled && g.action?.Method != height);
                        gizmo.action();
                        var menu = Find.WindowStack.WindowOfType<FloatMenu>();
                        var label = selected?.label ?? "CE_NoBP".Translate().ToString();
                        var option = menu.options.Single(o => string.Equals(o.Label, label, StringComparison.OrdinalIgnoreCase) && !o.Disabled);
                        menu.Close(false);
                        option.action();
                    };
                    steps.Enqueue(new Step(players[selected == null ? 0 : 1], comp, part, Choose, Read, $"{next}/{selected?.defName}"));
                }
            }
            return new Prepared(steps, pawn.thingIDNumber);
        }

        private Prepared PrepareRifleReload()
        {
            var pawn = fixtures.Formation[0];
            var rifle = fixtures.Rifle;
            var ammo = HskEquipmentSelection.Component(rifle.AllComps, Ce("CompAmmoUser"), rifle.def.defName);
            var ammoDef = (ThingDef)Property(ammo, "CurrentAmmo");
            int rounds = (int)Property(ammo, "CurMagCount");
            int perItem = (int)Property(ammo, "CurAmmoCount");
            int InPack() => pawn.inventory.innerContainer.Where(t => t.def == ammoDef).Sum(t => t.stackCount);
            if (rounds <= 0 || perItem <= 0 || rounds % perItem != 0)
                throw new InvalidOperationException("Expected a full rifle magazine with whole cartridges.");
            var commandType = Ce("Command_Reload");
            var unload = Command(commandType, "SyncedTryUnload");
            var reload = Command(ammo.GetType(), "SyncedTryStartReload");
            Command_Action Gizmo() => ammo.CompGetGizmosExtra().OfType<Command_Action>().Single(g => g.GetType() == commandType);
            Action Unload()
            {
                var menu = (List<FloatMenuOption>)AccessTools.Method(commandType, "BuildAmmoOptions").Invoke(Gizmo(), null);
                return menu.SingleOrDefault(o => !o.Disabled && o.Label == "CE_UnloadLabel".Translate().ToString())?.action;
            }
            string Read() => $"{Property(ammo, "CurMagCount")}/{InPack()}";
            string Order() => pawn.CurJob?.def.defName == "ReloadWeapon" && pawn.CurJob.targetB.Thing == rifle &&
                pawn.CurJob.playerForced ? "reload-ordered" : "missing-reload-order";
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], null, unload, Unload, Read, $"0/{InPack() + rounds / perItem}"),
                new Step(players[0], ammo, reload, () => Gizmo().action, Order, "reload-ordered"),
            }), rifle.thingIDNumber);
        }

        private Prepared PrepareCiwsFilter()
        {
            var turret = OrderFixture("mp-ce-interceptor") as Building ?? fixtures.Turret;
            if (!Ce("Building_CIWS_CE").IsInstanceOfType(turret))
                return Prepared.Skip("turret-without-ciws");
            var ignored = (List<ThingDef>)Field(turret, "ignoredDefs");
            var eq = (CompEquippable)Property(turret, "GunCompEq");
            var target = eq.AllVerbs.Where(Ce("VerbCIWS").IsInstanceOfType)
                .SelectMany(v => (IEnumerable<ThingDef>)Property(Property(v, "Props"), "AllTargets"))
                .Where(d => !ignored.Contains(d)).OrderBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (target == null)
                return Prepared.Skip("no-ciws-target-to-filter");
            var original = ignored.ToList();
            var changed = original.Append(target).ToList();
            var method = Command(typeof(HskCeCiws), "SetIgnoredTargets");
            string Names(IEnumerable<ThingDef> defs) => string.Join(",", defs.Select(d => d.defName));
            Step Set(int actor, List<ThingDef> defs) => InvokeStep(actor, null, method, () => new object[] { turret, defs },
                () => Names(ignored), Names(defs));
            return new Prepared(new Queue<Step>(new[] { Set(1, changed), Set(0, original) }), turret.thingIDNumber);
        }

        private Prepared PrepareFireArc()
        {
            var turret = OrderFixture("mp-ce-interceptor") as Building ?? fixtures.Turret;
            var arc = turret.AllComps.FirstOrDefault(Ce("CompFireArc").IsInstanceOfType);
            if (arc == null)
                return Prepared.Skip("fixture-turret-without-fire-arc");
            var method = Command(typeof(HskCeFireArc), "SetConfiguration");
            float angle = (float)Field(arc, "CurrentCenterAngle");
            float width = (float)Field(arc, "CurrentSpan");
            bool enabled = (bool)Field(arc, "turnedOn");
            string State(float a, float w, bool on) => FormattableString.Invariant($"{a:R}/{w:R}/{on}");
            string Read() => State((float)Field(arc, "CurrentCenterAngle"), (float)Field(arc, "CurrentSpan"), (bool)Field(arc, "turnedOn"));
            Step Set(int actor, bool on) => InvokeStep(actor, null, method, () => new object[] { arc, angle, width, on, true },
                Read, State(angle, width, on));
            return new Prepared(new Queue<Step>(new[] { Set(1, !enabled), Set(0, enabled) }), turret.thingIDNumber);
        }

        private Prepared PrepareLoadout()
        {
            var steps = new Queue<Step>();
            var manager = Ce("LoadoutManager");
            var dialog = Ce("Dialog_ManageLoadouts");
            var loadoutType = Ce("Loadout");
            var pawn = fixtures.Formation[0];
            var weapon = fixtures.Platform?.def ?? fixtures.Rifle.def;
            var knife = fixtures.Knife.def;
            var label = $"HSK command test {pawn.thingIDNumber}";
            string renamed = label + " edited";
            IList Loadouts() => (IList)AccessTools.Property(manager, "Loadouts").GetValue(null);
            object FindTest() => Loadouts().Cast<object>().SingleOrDefault(obj =>
                (string)Field(obj, "label") == label || (string)Field(obj, "label") == renamed);
            string Name() => FindTest() is { } found ? (string)Field(found, "label") : "absent";
            IList Slots() => (IList)Property(FindTest(), "OwnSlots");
            string Contents() => string.Join(",", Slots().Cast<object>().Select(slot =>
                $"{((Def)Field(slot, "_def")).defName}*{Property(slot, "count")}"));
            if (FindTest() != null)
                throw new InvalidOperationException("Fixture loadout name already in use.");
            void Edit(string name, Func<object[]> args, Func<string> read, string expected) =>
                steps.Enqueue(InvokeStep((steps.Count + 1) % 2, null, Command(dialog, name), args, read, expected));
            Edit("AddLoadoutExpose", () => new[] { Activator.CreateInstance(loadoutType, label) }, Name, label);
            Edit("SyncedSetName", () => new[] { FindTest(), renamed }, Name, renamed);
            Edit("AddLoadoutSlotSpecific", () => new object[] { FindTest(), weapon, 1 }, Contents, $"{weapon.defName}*1");
            Edit("SetSlotCount", () => new object[] { FindTest(), 0, 2 }, Contents, $"{weapon.defName}*2");
            Edit("ChangeCountType", () => new object[] { FindTest(), 0 }, () => Property(Slots()[0], "countType").ToString(), "dropExcess");
            Edit("AddLoadoutSlotSpecific", () => new object[] { FindTest(), knife, 1 }, Contents, $"{weapon.defName}*2,{knife.defName}*1");
            Edit("MoveSlot", () => new object[] { FindTest(), 1, 0 }, Contents, $"{knife.defName}*1,{weapon.defName}*2");
            if (fixtures.Platform != null)
            {
                var attachment = (ThingDef)Field(((IList)Field(weapon, "attachmentLinks"))[0], "attachment");
                var commit = AccessTools.Method(typeof(HskCeAttachments), "QueueSlotChange");
                var entry = Command(typeof(HskCeAttachments), "SetSlotAttachments");
                string SlotAttachments() => string.Join(",", ((IList)Property(Slots()[1], "attachments")).Cast<Def>().Select(d => d.defName));
                foreach (bool add in new[] { true, false })
                {
                    steps.Enqueue(new Step(players[add ? 1 : 0], null, entry,
                        () => () => commit.Invoke(null, new object[] { Slots()[1], add ? new List<ThingDef> { attachment } : new List<ThingDef>() }),
                        SlotAttachments, add ? attachment.defName : ""));
                }
            }
            Edit("RemoveSlot", () => new object[] { FindTest(), 0 }, Contents, $"{weapon.defName}*2");
            var assign = Command(Ce("PawnColumnWorker_Loadout"), "SetLoadout");
            var defaultLoadout = AccessTools.Property(manager, "DefaultLoadout").GetValue(null);
            var parentEntry = Command(typeof(HskCeLoadoutSync), "SetParent");
            var parentProperty = AccessTools.Property(loadoutType, "parentID");
            foreach (int parentId in new[] { (int)Field(defaultLoadout, "uniqueID"), 0 })
                steps.Enqueue(new Step(players[parentId == 0 ? 0 : 1], null, parentEntry,
                    () => () => parentProperty.SetValue(FindTest(), parentId), () => parentProperty.GetValue(FindTest()).ToString(),
                    parentId.ToString()));
            string Assigned() => ((IDictionary)AccessTools.Property(manager, "AssignedLoadouts").GetValue(null))[pawn] is { } assigned
                ? (string)Field(assigned, "label") : "unassigned";
            steps.Enqueue(InvokeStep(1, null, assign, () => new[] { pawn, FindTest() }, Assigned, renamed));
            Edit("RemoveLoadout", () => new[] { FindTest() }, () => $"{Name()}/{Assigned()}", $"absent/{Field(defaultLoadout, "label")}");
            return new Prepared(steps, pawn.thingIDNumber);
        }

        private Prepared PreparePersonalLoadouts()
        {
            var manager = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
            if (manager == null) return Prepared.Skip("extended-loadout-unavailable");
            var register = (IDictionary)AccessTools.Field(manager, "assignedLoadoutsMulti").GetValue(null);
            var owners = fixtures.Formation.Take(2).ToArray();
            var dialog = Ce("Dialog_ManageLoadouts");
            var weapon = fixtures.Rifle.def;
            var generic = ((IEnumerable)AccessTools.Property(typeof(DefDatabase<>).MakeGenericType(Ce("LoadoutGenericDef")),
                "AllDefsListForReading").GetValue(null)).Cast<Def>().OrderBy(d => d.defName, StringComparer.Ordinal).First();
            object Personal(int i) => Property(register[owners[i]], "PersonalLoadout");
            string Slots(object slots) => string.Join(",", ((IList)slots).Cast<object>().Select(s =>
                $"{((Def)Field(s, "_def")).defName}*{Property(s, "count")}"));
            string State() => string.Join("|", owners.Select((pawn, i) =>
                $"{pawn.thingIDNumber}:{Slots(Property(Personal(i), "OwnSlots"))}/{Slots(Property(register[pawn], "Slots"))}"));
            string Expected(string a, string b) =>
                $"{owners[0].thingIDNumber}:{a}/{a}|{owners[1].thingIDNumber}:{b}/{b}";
            if (State() != Expected("", "")) throw new InvalidOperationException("Expected two empty fixture loadouts.");
            var steps = new Queue<Step>();
            void Edit(int player, int owner, string name, object[] tail, string first, string second) =>
                steps.Enqueue(InvokeStep(player, null, Command(dialog, name),
                    () => new[] { Personal(owner) }.Concat(tail).ToArray(), State, Expected(first, second)));
            string rifle = weapon.defName + "*2";
            int defaultCount = Math.Max(1, (int)Field(generic, "defaultCount"));
            int editedCount = defaultCount == 3 ? 4 : 3;
            string slot = generic.defName + "*" + defaultCount;
            string edited = generic.defName + "*" + editedCount;
            Edit(1, 0, "AddLoadoutSlotSpecific", new object[] { weapon, 2 }, rifle, "");
            Edit(0, 1, "AddLoadoutSlotGeneric", new object[] { generic }, rifle, slot);
            Edit(1, 1, "SetSlotCount", new object[] { 0, editedCount }, rifle, edited);
            Edit(0, 0, "RemoveSlot", new object[] { 0 }, "", edited);
            Edit(1, 1, "RemoveSlot", new object[] { 0 }, "", "");
            return new Prepared(steps, owners[0].thingIDNumber);
        }

        private Prepared PrepareLoadoutColumns()
        {
            var extended = AccessTools.TypeByName("CombatExtended.ExtendedLoadout.LoadoutMulti_Manager");
            if (extended == null) return Prepared.Skip("extended-loadout-unavailable");
            var assignments = (IDictionary)AccessTools.Field(extended, "assignedLoadoutsMulti").GetValue(null);
            var pawns = fixtures.Formation.Take(2).ToArray();
            IList Columns(int owner) => (IList)Property(assignments[pawns[owner]], "Loadouts");
            int column = Columns(0).Count - 1;
            if (column < 0) throw new InvalidOperationException("Fixture has no loadout columns.");
            var previous = Columns(0)[column];
            var dialog = Ce("Dialog_ManageLoadouts");
            var manager = Ce("LoadoutManager");
            string label = $"HSK column test {pawns[0].thingIDNumber}";
            object TestList() => ((IList)AccessTools.Property(manager, "Loadouts").GetValue(null)).Cast<object>()
                .SingleOrDefault(list => (string)Field(list, "label") == label);
            string Name(object list) => (string)Field(list, "label") + "#" + Field(list, "uniqueID");
            string ColumnsState(bool expectedChange) => string.Join("|", pawns.Select((pawn, owner) =>
                pawn.thingIDNumber + ":" + string.Join(",", Columns(owner).Cast<object>().Select((list, i) =>
                    owner == 0 && i == column && expectedChange || ReferenceEquals(list, TestList()) ? "test" : Name(list)))));
            if (TestList() != null) throw new InvalidOperationException("Column fixture name already exists.");
            string original = ColumnsState(false), changed = ColumnsState(true);
            var steps = new Queue<Step>();
            steps.Enqueue(InvokeStep(1, null, Command(dialog, "AddLoadoutExpose"),
                () => new[] { Activator.CreateInstance(Ce("Loadout"), label) }, () => TestList() == null ? "absent" : "present", "present"));
            var set = Command(extended, "SetLoadout");
            steps.Enqueue(InvokeStep(1, null, set, () => new[] { pawns[0], TestList(), column },
                () => ColumnsState(false), changed));
            steps.Enqueue(InvokeStep(0, null, set, () => new[] { pawns[0], previous, column },
                () => ColumnsState(false), original));
            steps.Enqueue(InvokeStep(0, null, Command(dialog, "RemoveLoadout"), () => new[] { TestList() },
                () => TestList() == null ? ColumnsState(false) : "still-present", original));
            return new Prepared(steps, pawns[0].thingIDNumber);
        }

        private Prepared PrepareWeaponAttachments()
        {
            var platform = fixtures.Platform;
            if (platform == null)
                return Prepared.Skip("no-active-ce-weapon-platform-with-attachment-links");
            var entry = Command(typeof(HskCeAttachments), "SetWeaponAttachments");
            var windowType = Ce("Window_AttachmentsEditor");
            var link = ((IList)Field(platform.def, "attachmentLinks"))[0];
            var attachment = (Def)Field(link, "attachment");
            string Read() => string.Join(",", ((IList)Property(platform, "TargetConfig")).Cast<Def>().Select(d => d.defName));
            if (Read() != "")
                throw new InvalidOperationException("Expected a blank fixture attachment configuration.");
            Step Edit(bool add) => new(players[add ? 1 : 0], null, entry, () => () =>
            {
                var window = Activator.CreateInstance(windowType, platform);
                var editor = Field(window, "editor");
                AccessTools.Method(editor.GetType(), add ? "AddAttachment" : "RemoveAttachment").Invoke(editor, new[] { link, true });
                AccessTools.Method(windowType, "Apply").Invoke(window, null);
            }, Read, add ? attachment.defName : "");
            return new Prepared(new Queue<Step>(new[] { Edit(true), Edit(false) }), platform.thingIDNumber);
        }
    }
}
