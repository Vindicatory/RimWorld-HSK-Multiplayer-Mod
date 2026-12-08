using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Multiplayer.Client.Desyncs;
using Verse;
using Verse.AI;

namespace Multiplayer.Client.Patches;

internal static class HskSharedCandidateOrder
{
    private static bool Shared => Multiplayer.reloading || (Multiplayer.Client != null && !Multiplayer.InInterface);

    [HarmonyPatch]
    private static class SidearmsDecision
    {
        static bool Prepare() => TargetMethod() != null;
        static MethodBase TargetMethod() => AccessTools.TypeByName("PeteTimesSix.SimpleSidearms.Utilities.WeaponAssingment") is { } type
            ? AccessTools.DeclaredMethod(type, "equipBestWeaponFromInventoryByPreference") : null;

        static void Prefix(Pawn __0)
        {
            if (!HskCandidateDiagnostics.Collecting || __0?.inventory?.innerContainer is not { } contents)
                return;
            var weapons = contents.Where(item => item.def.IsWeapon).OrderBy(item => item.thingIDNumber);
            HskCandidateDiagnostics.Observe($"sidearms pawn={__0.thingIDNumber} job={__0.CurJob?.def?.defName} drafted={__0.Drafted} primary={__0.equipment?.Primary?.thingIDNumber} inventory=[{string.Join(",", weapons.Select(item => $"{item.thingIDNumber}x{item.stackCount}"))}]");
        }
    }

    [HarmonyPatch(typeof(DamageWorker), nameof(DamageWorker.ExplosionAffectCell))]
    private static class Blast
    {
        private static readonly MethodInfo thingsAt = AccessTools.Method(typeof(ThingGrid),
            nameof(ThingGrid.ThingsListAt), new[] { typeof(IntVec3) });

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                if (op.Calls(thingsAt))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(op).MoveBlocksFrom(op);
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(Blast), nameof(Contents));
                }
                yield return op;
            }
        }

        private static List<Thing> Contents(ThingGrid grid, IntVec3 cell, Explosion explosion)
        {
            var things = grid.ThingsListAt(cell);
            if (!Shared || things.Count < 2)
                return things;
            var ordered = HskDeterministicCandidates.Snapshot(things, thing => thing.thingIDNumber);
            if (HskCandidateDiagnostics.Collecting)
            {
                static IEnumerable<string> Targets(IEnumerable<Thing> candidates) => candidates.Where(thing =>
                        thing.def.category is not (ThingCategory.Mote or ThingCategory.Ethereal))
                    .Select(thing => thing.thingIDNumber.ToString());
                HskCandidateDiagnostics.Record($"blast={explosion.thingIDNumber} cell={cell}", Targets(things), Targets(ordered));
            }
            return ordered;
        }
    }

    [HarmonyPatch(typeof(AttackTargetFinder), "GetRandomShootingTargetByScore")]
    private static class Shooting
    {
        static void Prefix(ref List<IAttackTarget> __0, IAttackTargetSearcher __1)
        {
            if (Shared && __0.Count > 1)
            {
                var ordered = HskDeterministicCandidates.Snapshot(__0, target => target.Thing.thingIDNumber);
                if (HskCandidateDiagnostics.Collecting)
                {
                    static IEnumerable<string> Ids(IEnumerable<IAttackTarget> targets) =>
                        targets.Select(target => target.Thing.thingIDNumber.ToString());
                    HskCandidateDiagnostics.Record($"shooting={__1.Thing.thingIDNumber}", Ids(__0), Ids(ordered));
                }
                __0 = ordered;
            }
        }
    }

    [HarmonyPatch(typeof(WanderUtility), nameof(WanderUtility.GetColonyWanderRoot))]
    private static class ColonyWander
    {
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                if (op.operand is MethodInfo { IsGenericMethod: true } choice && choice.DeclaringType == typeof(GenCollection))
                {
                    var element = choice.GetGenericArguments()[0];
                    if (choice.Name == "Shuffle" && element == typeof(Building))
                    {
                        yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(op).MoveBlocksFrom(op);
                        yield return CodeInstruction.Call(typeof(ColonyWander), nameof(OrderBuildings));
                    }
                    else if (choice.Name == "RandomElement" && element == typeof(IntVec3))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op).MoveBlocksFrom(op);
                        op.operand = AccessTools.DeclaredMethod(typeof(ColonyWander), nameof(ChooseCell));
                    }
                    else if (choice.Name == "TryRandomElement" && element == typeof(Pawn))
                    {
                        op.operand = AccessTools.DeclaredMethod(typeof(ColonyWander), nameof(TryChoosePawn));
                    }
                }
                yield return op;
            }
        }

        private static void OrderBuildings(IList<Building> buildings)
        {
            if (!Shared)
                return;
            // The caller shuffles this private work buffer in place.
            var ordered = HskDeterministicCandidates.Snapshot(buildings, building => building.thingIDNumber);
            for (int index = 0; index < ordered.Count; index++)
                buildings[index] = ordered[index];
        }

        private static IntVec3 ChooseCell(IEnumerable<IntVec3> cells, Pawn pawn)
        {
            if (!Shared)
                return cells.RandomElement();
            var ordered = HskDeterministicCandidates.Snapshot(cells, cell => (cell.x, cell.z, cell.y));
            if (HskCandidateDiagnostics.Collecting)
                HskCandidateDiagnostics.Record($"wander={pawn.thingIDNumber}", cells.Select(cell => cell.ToString()),
                    ordered.Select(cell => cell.ToString()));
            return ordered.RandomElement();
        }

        private static bool TryChoosePawn(IEnumerable<Pawn> pawns, out Pawn result) =>
            (Shared ? HskDeterministicCandidates.Snapshot(pawns, pawn => pawn.thingIDNumber) : pawns).TryRandomElement(out result);
    }
}
