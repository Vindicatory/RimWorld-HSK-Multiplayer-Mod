using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareHospitality(HskFullGameplay game, Map map, HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var componentType = AccessTools.TypeByName("Hospitality.Hospitality_MapComponent");
        if (componentType == null || map.GetComponent(componentType) is not { } component) return;

        var guestBed = AccessTools.TypeByName("Hospitality.Building_GuestBed");
        var vending = AccessTools.TypeByName("Hospitality.CompVendingMachine");
        AddBuilding("hospitality-bed", d => guestBed.IsAssignableFrom(d.thingClass) &&
            d.defName.EndsWith("Guest", StringComparison.Ordinal) &&
            DefDatabase<ThingDef>.GetNamedSilentFail(d.defName.Substring(0, d.defName.Length - "Guest".Length)) != null);
        AddBuilding("hospitality-vending", d => d.comps?.Any(c => vending.IsAssignableFrom(c.compClass)) == true);

        var faction = Find.FactionManager.AllFactionsVisible
            .Where(f => !f.IsPlayer && f.def.humanlikeFaction && !f.HostileTo(Faction.OfPlayer) && !f.defeated)
            .OrderBy(f => f.loadID).FirstOrDefault();
        if (faction == null) return;
        var site = CandidateCells(map).FirstOrFallback(c =>
            footprint.TryReserve(new CellRect(c.x, c.z, 3, 1).Cells), IntVec3.Invalid);
        if (!site.IsValid) return;

        var compType = AccessTools.TypeByName("Hospitality.CompGuest");
        var guests = new List<Pawn>();
        var visitType = AccessTools.TypeByName("Hospitality.LordJob_VisitColony");
        var reset = AccessTools.DeclaredMethod(compType, "ResetForGuest");
        for (int i = 0; i < 3; i++)
        {
            var guest = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, faction,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, allowFood: false,
                allowAddictions: false, dontGiveWeapon: true));
            created.Add(guest);
            GenSpawn.Spawn(guest, site + new IntVec3(i, 0, 0), map);
            guests.Add(guest);
            Keep($"hospitality-guest-{i}", guest);
        }
        var visit = (LordJob)Activator.CreateInstance(visitType, faction, site, 30000, false);
        var lord = LordMaker.MakeNewLord(faction, visit, map, guests);
        foreach (var guest in guests)
            if (guest.AllComps.FirstOrDefault(compType.IsInstanceOfType) is { } comp)
                reset.Invoke(comp, new object[] { lord });
        AccessTools.DeclaredMethod(componentType, "RefreshGuestListTotal").Invoke(component, null);

        void AddBuilding(string key, Predicate<ThingDef> matches)
        {
            var def = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(d => d.category == ThingCategory.Building && d.CanHaveFaction && matches(d))
                .OrderBy(d => d.Size.Area).ThenBy(d => d.defName, StringComparer.Ordinal).FirstOrDefault();
            if (def == null) return;
            var location = FindBuildingSite(map, footprint, def);
            if (location.Building.IsValid)
                Keep(key, SpawnBuilding(map, def, location.Building, Faction.OfPlayer, created));
        }

        void Keep(string key, Thing thing)
        {
            game.ExtraFixtures.Add(key, thing);
            game.ExtraIds.Add(thing.thingIDNumber);
        }
    }
}
