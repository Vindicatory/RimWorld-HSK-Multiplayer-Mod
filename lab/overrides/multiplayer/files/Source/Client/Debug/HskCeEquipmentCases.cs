using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.Client.Patches;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareBipod()
        {
            var rifle = (fixtures.ExtraFixtures.GetValueOrDefault("ce-bipod") as Pawn)?.equipment.Primary;
            if (rifle == null) return Prepared.Skip("no-equipped-bipod-fixture");
            var type = Ce("BipodComp");
            var comp = HskEquipmentSelection.Component(rifle.AllComps, type, rifle.def.defName);
            var deploy = Command(type, "DeployUpBipod");
            var close = Command(type, "CloseBipod");
            Action Control(MethodInfo method) => comp.CompGetGizmosExtra().OfType<Command_Action>()
                .FirstOrDefault(g => !g.Disabled && g.action?.Method == method)?.action;
            if (Control(deploy) == null)
                return Prepared.Skip("manual-bipod-control-unavailable");
            string Read() => $"{Field(comp, "ShouldSetUpint")}/{Field(comp, "IsSetUpRn")}";
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], comp, deploy, () => Control(deploy), Read, "True/False"),
                new Step(players[0], comp, close, () => Control(close), Read, "False/False"),
            }), rifle.thingIDNumber);
        }

        private Prepared PrepareUnderBarrel(string fixture)
        {
            var rifle = (fixtures.ExtraFixtures.GetValueOrDefault(fixture) as Pawn)?.equipment.Primary;
            if (rifle == null) return Prepared.Skip("no-equipped-underbarrel-fixture");
            var type = Ce("CompUnderBarrel");
            var comp = HskEquipmentSelection.Component(rifle.AllComps, type, rifle.def.defName);
            var ammo = (ThingComp)Property(comp, "CompAmmo");
            var modes = (ThingComp)Property(comp, "CompFireModes");
            var verb = ((CompEquippable)Property(comp, "CompEq")).PrimaryVerb;
            var originalAmmoProps = ammo.props;
            var originalModeProps = modes.props;
            var originalVerb = verb.verbProps;
            var alternateAmmoProps = Field(comp.props, "propsUnderBarrel");
            var alternateModeProps = Field(comp.props, "propsFireModesUnderBarrel");
            var alternateVerb = (VerbProperties)Field(comp.props, "verbPropsUnderBarrel");
            bool shared = (bool)Property(comp, "OneAmmoHolder");
            var loaded = (ThingDef)Property(ammo, "CurrentAmmo");
            int rounds = (int)Property(ammo, "CurMagCount");
            var initialSelected = (ThingDef)Property(ammo, "SelectedAmmo");
            var alternateLoaded = loaded;
            int alternateRounds = rounds;
            if (!shared)
            {
                var set = Field(alternateAmmoProps, "ammoSet");
                var links = (IList)Field(set, "ammoTypes");
                alternateLoaded = (ThingDef)Field(comp, "UnderBarrelLoadedAmmo") ?? (ThingDef)Field(links[0], "ammo");
                alternateRounds = (int)Field(comp, "UnderBarrelMagCount");
            }
            var enter = Command(type, "SwitchToUB");
            var exit = Command(type, "SwithToB");
            Action Control() => comp.CompGetGizmosExtra().OfType<Command_Action>().FirstOrDefault(g => !g.Disabled)?.action;
            string State(bool alternate, bool correctProps, VerbProperties props, ThingDef current, ThingDef selected, int count) =>
                FormattableString.Invariant($"{alternate}/{correctProps}/{props.range:R}/{props.warmupTime:R}/{props.burstShotCount}/{current?.defName}/{selected?.defName}/{count}");
            string Read()
            {
                bool alternate = (bool)Field(comp, "usingUnderBarrel");
                bool correctProps = ReferenceEquals(ammo.props, alternate ? alternateAmmoProps : originalAmmoProps) &&
                    ReferenceEquals(modes.props, alternate ? alternateModeProps : originalModeProps);
                return State(alternate, correctProps, verb.verbProps, (ThingDef)Property(ammo, "CurrentAmmo"),
                    (ThingDef)Property(ammo, "SelectedAmmo"), (int)Property(ammo, "CurMagCount"));
            }
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], comp, enter, Control, Read,
                    State(true, true, alternateVerb, alternateLoaded, shared ? initialSelected : alternateLoaded, alternateRounds)),
                new Step(players[0], comp, exit, Control, Read,
                    State(false, true, originalVerb, loaded, shared ? initialSelected : loaded, rounds)),
            }), rifle.thingIDNumber);
        }

        private Prepared PrepareLoadoutCopy()
        {
            var manager = Ce("LoadoutManager");
            var dialog = Ce("Dialog_ManageLoadouts");
            var database = typeof(DefDatabase<>).MakeGenericType(Ce("LoadoutGenericDef"));
            var defs = ((IEnumerable)AccessTools.Property(database, "AllDefs").GetValue(null)).Cast<Def>().ToArray();
            var generic = defs.Where(d => !(bool)Field(d, "isBasic")).OrderBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (generic == null) return Prepared.Skip("no-nonbasic-generic-loadout-slot");
            var loadouts = (IList)AccessTools.Property(manager, "Loadouts").GetValue(null);
            int Id(object value) => (int)Field(value, "uniqueID");
            int firstId = loadouts.Cast<object>().Select(Id).DefaultIfEmpty(0).Max() + 1;
            int copyId = firstId + 1;
            int initialCount = loadouts.Count;
            object ById(int id) => loadouts.Cast<object>().FirstOrDefault(l => Id(l) == id);
            IList Slots(object loadout) => (IList)Property(loadout, "OwnSlots");
            string Slot(Def def, int count, object policy) => $"{def.defName}*{count}/{policy}";
            string Default(Def def) => Slot(def, Math.Max(1, (int)Field(def, "defaultCount")), Field(def, "defaultCountType"));
            string Read(int id) => ById(id) is { } loadout
                ? $"{id}:{string.Join(",", Slots(loadout).Cast<object>().Select(s => Slot((Def)Field(s, "_def"), (int)Property(s, "count"), Property(s, "countType"))))}"
                : "missing";
            var basic = defs.Where(d => (bool)Field(d, "isBasic")).Select(Default).ToArray();
            string sourceState = $"{firstId}:{string.Join(",", basic.Append(Default(generic)))}";
            string copyState = $"{copyId}:{string.Join(",", basic.Append(Default(generic)))}";
            Window window = null;
            Step DialogAction(int actor, string name, Func<object> source, Func<string> read, string expected)
            {
                var method = Command(dialog, name);
                Action Control() => () =>
                {
                    var loadout = source();
                    window = (Window)Activator.CreateInstance(dialog, new[] { loadout });
                    Find.WindowStack.Add(window);
                    method.Invoke(null, name == "NewLoadout" ? null : new[] { loadout });
                };
                string CloseWindow()
                {
                    window?.Close(false);
                    window = null;
                    return "loadout-dialog-step";
                }
                return new Step(players[actor], null, method, Control, read, expected, CloseWindow);
            }

            var add = Command(dialog, "AddLoadoutSlotGeneric");
            var remove = Command(dialog, "RemoveLoadout");
            string ReadCopy()
            {
                var source = ById(firstId);
                var copy = ById(copyId);
                if (source == null || copy == null || (string)Field(source, "label") == (string)Field(copy, "label") ||
                    Slots(source).Cast<object>().Zip(Slots(copy).Cast<object>(), ReferenceEquals).Any(same => same))
                    return "invalid-copy";
                return $"{Read(firstId)}|{Read(copyId)}|{loadouts.Count}";
            }
            return new Prepared(new Queue<Step>(new[]
            {
                DialogAction(1, "NewLoadout", () => null, () => $"{Read(firstId)}|{loadouts.Count}",
                    $"{firstId}:{string.Join(",", basic)}|{initialCount + 1}"),
                InvokeStep(0, null, add, () => new[] { ById(firstId), generic }, () => Read(firstId), sourceState),
                DialogAction(0, "CopyLoadout", () => ById(firstId), ReadCopy, $"{sourceState}|{copyState}|{initialCount + 2}"),
                InvokeStep(1, null, remove, () => new[] { ById(copyId) },
                    () => $"{Read(firstId)}|{Read(copyId)}", $"{sourceState}|missing"),
                InvokeStep(0, null, remove, () => new[] { ById(firstId) },
                    () => $"{Read(firstId)}|{loadouts.Count}", $"missing|{initialCount}"),
            }), fixtures.Formation[0].thingIDNumber);
        }
    }
}
