using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Multiplayer.API;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskCeAttachments
{
    private static readonly Type weaponType = AccessTools.TypeByName("CombatExtended.WeaponPlatform");
    private static readonly Type editorType = CeType("Window_AttachmentsEditor");
    private static readonly Type slotType = CeType("LoadoutSlot");
    private static readonly Type loadoutType = CeType("Loadout");
    private static readonly Type managerType = CeType("LoadoutManager");
    private static readonly Type loadoutDialog = CeType("Dialog_ManageLoadouts");
    private static readonly FieldInfo weapon = Field(editorType, "weapon");
    private static readonly FieldInfo editor = Field(editorType, "editor");
    private static readonly FieldInfo callback = Field(editorType, "applyAction");
    private static readonly PropertyInfo config = Property(editor?.FieldType, "CurConfig");
    private static readonly PropertyInfo targetConfig = Property(weaponType, "TargetConfig");
    private static readonly FieldInfo linkDef = Field(CeType("AttachmentLink"), "attachment");
    private static readonly MethodInfo update = Method(weaponType, "UpdateConfiguration");
    private static readonly MethodInfo tryJob = Method(CeType("WorkGiver_ModifyWeapon"), "TryGetModifyWeaponJob");
    private static readonly PropertyInfo wielder = Property(weaponType, "Wielder");
    private static readonly FieldInfo installed = Field(weaponType, "attachments");
    private static readonly FieldInfo platformLinks = Field(CeType("WeaponPlatformDef"), "attachmentLinks");
    private static readonly PropertyInfo loadouts = Property(managerType, "Loadouts");
    private static readonly MethodInfo loadoutById = Method(managerType, "GetLoadoutById");
    private static readonly FieldInfo loadoutId = Field(loadoutType, "uniqueID");
    private static readonly PropertyInfo slots = Property(loadoutType, "OwnSlots");
    private static readonly PropertyInfo slotPlatform = Property(slotType, "weaponPlatformDef");
    private static readonly PropertyInfo slotAttachments = Property(slotType, "attachments");

    private static Type CeType(string name) => weaponType?.Assembly.GetType("CombatExtended." + name);
    private static FieldInfo Field(Type type, string name) => type == null ? null : AccessTools.DeclaredField(type, name);
    private static PropertyInfo Property(Type type, string name) => type == null ? null : AccessTools.DeclaredProperty(type, name);
    private static MethodInfo Method(Type type, string name) => type == null ? null : AccessTools.DeclaredMethod(type, name);

    private static bool LoadoutsReady => loadouts != null && slots != null && loadoutId != null &&
        loadoutById != null && slotPlatform != null && slotAttachments != null;

    private static IEnumerable<object> Links(IEnumerable links) => links.Cast<object>();

    [HarmonyPatch]
    private static class ClearLoadoutSlot
    {
        private static MethodInfo handler;
        private static FieldInfo capturedSlot;

        private static bool Prepare()
        {
            if (!LoadoutsReady || loadoutDialog == null)
                return false;
            var candidates = loadoutDialog.GetNestedTypes(BindingFlags.NonPublic)
                .SelectMany(type => AccessTools.GetDeclaredMethods(type))
                .Where(method => method.Name.StartsWith("<DrawSlot>", StringComparison.Ordinal) && method.ReturnType == typeof(void)
                    && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(new[] { typeof(int) }))
                .Select(method => (Method: method, Slot: method.DeclaringType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(field => field.FieldType == slotType)))
                .Where(candidate => candidate.Slot != null).ToArray();
            if (candidates.Length != 1)
                return false;
            (handler, capturedSlot) = candidates[0];
            return true;
        }

        private static MethodBase TargetMethod() => handler;

        private static bool Prefix(object __instance, int __0)
        {
            if (!HskCeUiCommit.ShouldSyncSlotClear(Multiplayer.ShouldSync, __0))
                return true;
            if (capturedSlot.GetValue(__instance) is { } slot)
                QueueSlotChange(slot, new List<ThingDef>());
            return false;
        }
    }

    [HarmonyPatch]
    private static class Apply
    {
        private static MethodBase TargetMethod() => Method(editorType, "Apply");
        private static bool Prepare() => TargetMethod() != null && weapon != null && editor != null && config != null &&
            linkDef != null && targetConfig != null && update != null && tryJob != null && wielder != null
            && installed != null && platformLinks != null;

        private static bool Prefix(object __instance)
        {
            if (!Multiplayer.ShouldSync)
                return true;
            var selected = Links((IEnumerable)config.GetValue(editor.GetValue(__instance)))
                .Select(link => (ThingDef)linkDef.GetValue(link)).ToList();
            if (weapon.GetValue(__instance) is ThingWithComps item)
            {
                SetWeaponAttachments(item, selected);
                if (Prefs.DevMode && DebugSettings.godMode)
                    InstallImmediately(item, selected);
                return false;
            }

            // CE uses a second editor constructor for the attachments of a saved loadout slot.
            if (LoadoutsReady && (callback?.GetValue(__instance) as Delegate)?.Target is { } closure
                && closure.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(member => member.FieldType == slotType)?.GetValue(closure) is { } slot
                && QueueSlotChange(slot, selected))
                return false;
            return true;
        }
    }

    [SyncMethod]
    private static void SetWeaponAttachments(ThingWithComps item, List<ThingDef> selected)
    {
        if (weaponType?.IsInstanceOfType(item) != true || item.Destroyed || selected == null)
            return;
        var list = (IList)Activator.CreateInstance(targetConfig.PropertyType);
        foreach (var def in selected.Where(def => linkDef.FieldType.IsInstanceOfType(def)))
            list.Add(def);
        targetConfig.SetValue(item, list);
        if (wielder.GetValue(item) is Pawn pawn && tryJob.Invoke(null, new object[] { pawn, item }) is Job job)
            pawn.jobs.StartJob(job, JobCondition.InterruptOptional);
    }

    [SyncMethod(debugOnly = true)]
    private static void InstallImmediately(ThingWithComps item, List<ThingDef> selected)
    {
        if (weaponType?.IsInstanceOfType(item) != true || item.Destroyed || selected == null)
            return;
        var links = Links((IEnumerable)platformLinks.GetValue(item.def)).ToList();
        var attachments = (IList)installed.GetValue(item);
        attachments.Clear();
        foreach (var def in selected)
            if (links.FirstOrDefault(link => linkDef.GetValue(link) == def) is { } link)
                attachments.Add(link);
        update.Invoke(item, null);
    }

    private static bool QueueSlotChange(object slot, List<ThingDef> selected)
    {
        foreach (object loadout in (IEnumerable)loadouts.GetValue(null))
        {
            int index = ((IList)slots.GetValue(loadout)).IndexOf(slot);
            if (index < 0)
                continue;
            SetSlotAttachments((int)loadoutId.GetValue(loadout), index, (ThingDef)slotPlatform.GetValue(slot), selected);
            return true;
        }
        return false;
    }

    [SyncMethod]
    private static void SetSlotAttachments(int id, int index, ThingDef platform, List<ThingDef> selected)
    {
        if (!LoadoutsReady || selected == null || loadoutById.Invoke(null, new object[] { id }) is not { } loadout
            || slots.GetValue(loadout) is not IList entries || index < 0 || index >= entries.Count
            || !HskCeUiCommit.MatchesSlot(index, entries.Count, slotPlatform.GetValue(entries[index]), platform)
            || slotAttachments.GetValue(entries[index]) is not IList attachments)
            return;
        attachments.Clear();
        foreach (var def in selected.Where(def => linkDef.FieldType.IsInstanceOfType(def)))
            attachments.Add(def);
    }
}
