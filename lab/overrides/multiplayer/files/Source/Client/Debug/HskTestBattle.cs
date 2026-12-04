using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LudeonTK;
using Multiplayer.Client.Desyncs;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static class HskTestBattle
{
    private static readonly Type ammoUser = AccessTools.TypeByName("CombatExtended.CompAmmoUser");
    private static readonly PropertyInfo ammoType = ammoUser == null ? null : AccessTools.Property(ammoUser, "CurrentAmmo");
    private static readonly PropertyInfo magSize = ammoUser == null ? null : AccessTools.Property(ammoUser, "MagSize");
    private static readonly MethodInfo resetMagazine = ammoUser == null || ammoType == null ? null :
        AccessTools.DeclaredMethod(ammoUser, "ResetAmmoCount", new[] { ammoType.PropertyType });

    private sealed record Fighter(Pawn Pawn, IntVec3 Cell, Rot4 Facing, string Generation);

    [DebugAction("HSK Multiplayer Lab", "Spawn test battle (5 vs 5)", actionType = DebugActionType.ToolMap,
        allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void SpawnBattle()
    {
        bool multiplayer = Multiplayer.Client != null;
        if (multiplayer && (!Multiplayer.ExecutingCmds || Multiplayer.GameComp?.debugMode != true))
            return;
        // During catch-up, replay the debug order just like any other map mutation.
        var map = multiplayer ? Multiplayer.MapContext : Find.CurrentMap;
        if (map == null)
            return;

        var mouse = UI.MouseCell();
        var plan = HskBattleLayout.Plan(new HskBattleLayout.Cell(mouse.x, mouse.z), position => Available(map, ToCell(position)));
        if (plan == null || !GenSight.LineOfSight(ToCell(plan.Player[0]), ToCell(plan.Opponent[0]), map))
        {
            Log.Warning("HSK battle needs clear ground to the west and east of the cursor.");
            return;
        }

        var player = Faction.OfPlayer;
        if (player == null)
        {
            Log.Warning("HSK battle needs a player faction on the current map.");
            return;
        }
        var kinds = DefDatabase<PawnKindDef>.AllDefsListForReading
            .Where(kind => kind.race?.race?.Humanlike == true && kind.race.thingClass == typeof(Pawn) &&
                kind.combatPower > 0f && kind.weaponMoney.max > 0f && kind.weaponTags is { Count: > 0 } &&
                HskBattleEligibility.SupportsOrdinaryGeneration(kind))
            .OrderBy(kind => kind.defName, StringComparer.Ordinal).ToArray();
        var enemies = Find.FactionManager.AllFactions
            .Where(faction => !faction.IsPlayer && !faction.Hidden && !faction.defeated && faction.HostileTo(player) &&
                kinds.Any(kind => kind.defaultFactionType == faction.def))
            .OrderBy(faction => faction.loadID).ToArray();
        if (enemies.Length == 0)
        {
            Log.Warning("HSK battle needs an existing hostile faction with armed humanoid pawn kinds.");
            return;
        }

        var enemy = enemies[Rand.Range(0, enemies.Length)];
        var enemyKinds = kinds.Where(kind => kind.defaultFactionType == enemy.def).ToArray();
        var backupWeapons = DefDatabase<ThingDef>.AllDefsListForReading
            .Where(def => def.IsMeleeWeapon && def.equipmentType == EquipmentType.Primary && def.techLevel <= TechLevel.Industrial)
            .OrderBy(def => def.defName, StringComparer.Ordinal).ToArray();
        var fighters = new List<Fighter>(HskBattleLayout.TeamSize * 2);
        try
        {
            GenerateSquad(map, player, kinds, backupWeapons, plan.Player, Rot4.East, fighters);
            GenerateSquad(map, enemy, enemyKinds, backupWeapons, plan.Opponent, Rot4.West, fighters);
            foreach (var fighter in fighters)
            {
                GenSpawn.Spawn(fighter.Pawn, fighter.Cell, map, fighter.Facing);
                if (fighter.Pawn.Faction == player && fighter.Pawn.drafter != null)
                    fighter.Pawn.drafter.Drafted = true;
            }
            LordMaker.MakeNewLord(enemy, new LordJob_AssaultColony(enemy, canKidnap: false, canTimeoutOrFlee: false,
                canSteal: false), map, fighters.Where(fighter => fighter.Pawn.Faction == enemy).Select(fighter => fighter.Pawn));
        }
        catch (Exception exception)
        {
            foreach (var fighter in fighters)
                if (!fighter.Pawn.Destroyed)
                    fighter.Pawn.Destroy(DestroyMode.Vanish);
            Log.Error($"HSK battle could not place the squads: {exception}");
            return;
        }

        var fingerprint = LoadTickReport.Hash(fighters.Select(fighter => FighterState(fighter)));
        Log.Message(FormattableString.Invariant(
            $"HSK_BATTLE map={map.uniqueID} tick={TickPatch.Timer} player={player.loadID} enemy={enemy.loadID} teams={HskBattleLayout.TeamSize}v{HskBattleLayout.TeamSize} state={fingerprint} rng={Rand.StateCompressed} generation=[{string.Join("; ", fighters.Select(fighter => fighter.Generation))}]"));
    }

    private static string FighterState(Fighter fighter)
    {
        var pawn = fighter.Pawn;
        var weapon = pawn.equipment.Primary;
        var hediffs = pawn.health.hediffSet.hediffs.Select(hediff =>
            FormattableString.Invariant($"{hediff.def.defName}:{hediff.Part?.def.defName}:{hediff.Severity:R}"));
        return FormattableString.Invariant(
            $"{pawn.thingIDNumber}|{pawn.Faction.loadID}|{pawn.kindDef.defName}|{pawn.genes?.Xenotype?.defName}|{weapon.thingIDNumber}:{weapon.def.defName}|{fighter.Cell.x},{fighter.Cell.z}|{string.Join(",", hediffs)}");
    }

    private static void GenerateSquad(Map map, Faction faction, PawnKindDef[] kinds, ThingDef[] backupWeapons,
        IReadOnlyList<HskBattleLayout.Cell> positions, Rot4 facing, List<Fighter> fighters)
    {
        foreach (var position in positions)
        {
            var kind = kinds[Rand.Range(0, kinds.Length)];
            var before = Rand.StateCompressed;
            var xenotype = ModLister.BiotechInstalled ? ChooseXenotype(kind, faction) : null;
            // Reuse normal gear generation, including Combat Extended's starting ammunition.
            // Avoid reusing world pawns or generating relatives while creating the fixture.
            var request = new PawnGenerationRequest(kind, faction, tile: map.Tile, forceGenerateNewPawn: true,
                canGeneratePawnRelations: false, mustBeCapableOfViolence: true, forcedXenotype: xenotype);
            var pawn = PawnGenerator.GeneratePawn(request) ?? throw new InvalidOperationException($"Could not generate {kind.defName}.");
            var generation = FormattableString.Invariant(
                $"{kind.defName}:{xenotype?.defName ?? "-"}/{pawn.genes?.Xenotype?.defName ?? "-"}#{pawn.thingIDNumber}:{before}>{Rand.StateCompressed}");
            fighters.Add(new Fighter(pawn, ToCell(position), facing, generation));
            if (pawn.equipment?.Primary == null)
            {
                if (pawn.equipment == null || backupWeapons.Length == 0)
                    throw new InvalidOperationException($"No compatible weapon for {kind.defName}.");
                var weapon = backupWeapons[Rand.Range(0, backupWeapons.Length)];
                pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(weapon, GenStuff.DefaultStuffFor(weapon)));
            }
            LoadCombatExtendedWeapon(pawn);
        }
    }

    private static XenotypeDef ChooseXenotype(PawnKindDef kind, Faction faction)
    {
        // Core_SK's implicit selection reads a default faction that scenario setup can change.
        var set = (kind.useFactionXenotypes ? faction.def.xenotypeSet : null) ?? kind.xenotypeSet;
        var baseliner = XenotypeDefOf.Baseliner;
        var chances = new List<(XenotypeDef, float)>();
        if (set != null)
        {
            for (int i = 0; i < set.Count; i++)
                if (set[i].xenotype != null)
                    chances.Add((set[i].xenotype, set[i].chance));
            chances.Add((baseliner, set.BaselinerChance));
        }
        return HskBattleXenotypes.Choose(chances, baseliner, def => def.defName, Rand.Value);
    }

    private static void LoadCombatExtendedWeapon(Pawn pawn)
    {
        if (resetMagazine == null || magSize == null ||
            pawn.equipment.Primary.AllComps.Find(ammoUser.IsInstanceOfType) is not { } ammoComp)
            return;

        var weaponAmmo = ammoType.GetValue(ammoComp) as ThingDef;
        int capacity = (int)magSize.GetValue(ammoComp);
        if (capacity > 0)
            resetMagazine.Invoke(ammoComp, new object[] { weaponAmmo });

        // Keep the generated loadout and add a spare stack only if it has no matching rounds.
        var inventory = pawn.inventory?.innerContainer;
        if (weaponAmmo == null || inventory == null || inventory.Any(item => item.def == weaponAmmo))
            return;
        var spare = ThingMaker.MakeThing(weaponAmmo, GenStuff.DefaultStuffFor(weaponAmmo));
        spare.stackCount = Math.Min(weaponAmmo.stackLimit, Math.Max(12, capacity));
        if (!inventory.TryAdd(spare))
            spare.Destroy(DestroyMode.Vanish);
    }

    private static IntVec3 ToCell(HskBattleLayout.Cell position) => new(position.X, 0, position.Z);

    private static bool Available(Map map, IntVec3 cell) =>
        cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map) &&
        !cell.GetThingList(map).Any(thing => thing is Pawn or Building);
}
