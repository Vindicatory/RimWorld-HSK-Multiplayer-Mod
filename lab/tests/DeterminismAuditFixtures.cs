using System.Runtime.CompilerServices;

namespace AuditFixtures
{
    internal sealed class PawnWorkCheckpoint
    {
        private static Dictionary<Verse.Pawn, string> trackers = new();
        private Dictionary<Verse.Pawn, string> perInstance = new();
        public void ExposeData()
        {
            Verse.Scribe_Collections.Look(ref trackers, "Priorities", 3, 2);
            Verse.Scribe_Collections.Look(ref perInstance, "Local", 3, 2);
        }
    }

    internal sealed class RitualRoleWidgetFixture
    {
        private static readonly List<int> rolesGroupedTmp = new();

        public static void DrawPawnList(IEnumerable<int> roles)
        {
            rolesGroupedTmp.Clear();
            rolesGroupedTmp.AddRange(roles);
        }

        public static int TryAssignAnyRole() => rolesGroupedTmp.Count == 0 ? -1 : rolesGroupedTmp[0];

        public static int PickAfterRebuilding(IEnumerable<int> roles)
        {
            rolesGroupedTmp.Clear();
            rolesGroupedTmp.AddRange(roles);
            return rolesGroupedTmp.Count == 0 ? -1 : rolesGroupedTmp[0];
        }
    }

    internal static class CacheFixture
    {
        private static readonly Dictionary<int, bool> cachedResults = new();

        public static bool ForbiddenPrefix(int target, bool live)
        {
            if (cachedResults.TryGetValue(target, out bool result))
                return result;
            return live;
        }

        public static bool ReadLiveState(bool live) => live;
    }

    internal static class JobFixture
    {
        public static void SpeculativeUnload(bool needed)
        {
            var job = Verse.JobMaker.MakeJob();
            if (!needed)
                return;
            Publish(job);
        }

        public static void AllocateAfterGuard(bool needed)
        {
            if (!needed)
                return;
            Publish(Verse.JobMaker.MakeJob());
        }

        public static void ConsumeIdWithoutUsingIt() => RimWorld.UniqueIDsManager.GetNextJobID();

        public static int ReturnId() => RimWorld.UniqueIDsManager.GetNextJobID();

        public static bool ProbeWorkGiver(RimWorld.WorkGiver giver) => giver.NonScanJob() != null;

        public static Verse.Job ChooseNonScanWork(RimWorld.WorkGiver giver) => giver.NonScanJob();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Publish(Verse.Job job) => GC.KeepAlive(job);
    }

    internal static class JobInputFixture
    {
        private static readonly List<int> weaponListCached = new();

        public static Verse.Job? EquipFallback() =>
            CanEquip() ? Verse.JobMaker.MakeJob() : null;

        private static bool CanEquip() => !Verse.DebugSettings.godMode && weaponListCached.Count != 0;

        public static Verse.Job? JobOnCell() => Verse.Rand.Int > 0 ? Verse.JobMaker.MakeJob() : null;

        public static Verse.Job? JobOnThing(RimWorld.Pawn_MeleeVerbs weapon, Verse.Thing target) =>
            weapon.TryGetMeleeVerb(target) != null ? Verse.JobMaker.MakeJob() : null;

        public static bool Available() => CreateFallback() != null;

        private static Verse.Job CreateFallback() => Verse.JobMaker.MakeJob();

        public static IEnumerable<Verse.Thing> PotentialWorkThingsGlobal(RimWorld.ListerHaulables haulables) =>
            haulables.ThingsPotentiallyNeedingHauling();

        public static Verse.Job? OpportunisticHaul(Verse.Pawn pawn, int lastFrame) =>
            pawn != null && Verse.RealTime.frameCount != lastFrame ? Verse.JobMaker.MakeJob() : null;

        public static int DrawFrameLabel() => Verse.RealTime.frameCount;
    }

    internal sealed class UnsavedDetonationFixture
    {
        private int ticksToDetonation = 10;
        public void Tick()
        {
            if (--ticksToDetonation == 0)
                Explode();
        }
        public void ExposeData() { }
        private static void Explode() { }
    }

    internal sealed class SavedDetonationFixture
    {
        private int ticksToDetonation = 10;
        public void Tick()
        {
            if (--ticksToDetonation == 0)
                Explode();
        }
        public void ExposeData() => Verse.Scribe_Values.Look(ref ticksToDetonation, "ticksToDetonation");
        private static void Explode() { }
    }

    internal static class ForbidJobContextFixture
    {
        private static Verse.Pawn? currentWorker;

        public static void RememberJobWorker(Verse.Pawn actor) => currentWorker = actor;
        public static bool IsForbiddenForGuest() => currentWorker?.IsGuest == true;
    }

    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class SyncMethodAttribute : Attribute { }

    internal class FixtureTurret : Verse.Thing
    {
        private int target;

        public IEnumerable<Action> GetGizmos()
        {
            yield return ToggleLocally;
            yield return DrawOnly;
            yield return SendRegisteredCommand;
            yield return SetForbiddenAcrossAssemblies;
        }

        [SyncMethod]
        public override void OrderAttack(int next) => target = next;

        [SyncMethod]
        public void RegisteredAttack(int next) => target = next;

        [Multiplayer.API.SyncMethod]
        public void ApiOnlyAttack(int next) => target = next;

        private void ToggleLocally() => target = 1 - target;
        private static void DrawOnly() => GC.KeepAlive("label");
        private void SendRegisteredCommand() => RegisteredAttack(2);
        private static void SetForbiddenAcrossAssemblies() => ExternalCommand.ChangeForbidden();
    }

    internal static class FixtureSyncStartup
    {
        public static void Register()
        {
            var turret = Type.GetType("AuditFixtures.FixtureTurret");
            RegisterCommand(nameof(FixtureTurret.RegisteredAttack), turret);

            static void RegisterCommand(string method, Type? type) => Multiplayer.API.MP.RegisterSyncMethod(type, method);
        }
    }

    internal sealed class SavedWeaponProfile
    {
        private int fireMode;
        private readonly List<int> preview = new();
        private List<int> attachments = new();

        public List<int> Attachments => attachments;
        public void SetMode() => fireMode = 1;
        public void ClearPreview() => preview.Clear();

        public void ExposeData()
        {
            Verse.Scribe_Values.Look(ref fireMode, "mode");
            Verse.Scribe_Collections.Look(ref attachments, "attachments");
        }
    }

    internal sealed class WeaponProfileDialog : Verse.Window
    {
        public Action[] DrawSlot(SavedWeaponProfile profile) => new Action[]
        {
            () => profile.Attachments.Clear(),
            profile.SetMode,
            profile.ClearPreview,
        };
    }
}

namespace RimWorld
{
    internal sealed class ListerHaulables
    {
        public IEnumerable<Verse.Thing> ThingsPotentiallyNeedingHauling() => Array.Empty<Verse.Thing>();
    }

    internal sealed class Pawn_MeleeVerbs
    {
        public object? TryGetMeleeVerb(Verse.Thing target) => target;
    }

    internal sealed class WorkGiver
    {
        public Verse.Job NonScanJob() => Verse.JobMaker.MakeJob();
    }
}

namespace Verse
{
    internal static class RealTime
    {
        public static int frameCount = 1;
    }

    internal sealed class Pawn
    {
        public bool IsGuest { get; init; }
    }

    internal static class DebugSettings
    {
        public static bool godMode;
    }

    internal class Window { }

    internal static class Scribe_Values
    {
        public static void Look(ref int value, string label) { }
    }

    internal static class Scribe_Collections
    {
        public static void Look<K,V>(ref Dictionary<K,V> entries, string label, int keyMode, int valueMode) where K : notnull { }
        public static void Look<T>(ref List<T> values, string label, params object[] options) { }
    }

    internal class Thing
    {
        public virtual void OrderAttack(int next) { }
    }

    internal sealed class Job { }

    internal static class JobMaker
    {
        public static Job MakeJob() => new();
    }
}

namespace RimWorld
{
    internal static class UniqueIDsManager
    {
        public static int GetNextJobID() => 1;
    }
}

namespace Multiplayer.API
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class SyncMethodAttribute : Attribute { }

    internal static class MP
    {
        public static void RegisterSyncMethod(Type? type, string name) { }
    }
}

namespace Verse.AI.Group
{
    internal sealed class LordToil { }
}

namespace DubsMintMenus
{
    internal sealed class MP : Attribute { }

    internal static class MintPlantFixture
    {
        [MP]
        internal static void SetPlant() { }
    }
}

namespace AuditFixtures
{
    internal sealed class RaidCheckpoint
    {
        private Dictionary<Verse.Pawn, Verse.AI.Group.LordToil> broken = new();
        private Dictionary<Verse.Pawn, string> encoded = new();

        public void ExposeData()
        {
            Verse.Scribe_Collections.Look(ref broken, "broken", 3, 1);
            Verse.Scribe_Collections.Look(ref encoded, "encoded", 3, 1);
        }
    }
}
