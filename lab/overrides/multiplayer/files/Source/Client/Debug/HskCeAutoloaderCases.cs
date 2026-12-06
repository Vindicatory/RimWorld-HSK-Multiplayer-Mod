using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Multiplayer.Client;

internal static partial class HskCommandFixtures
{
    private static void PrepareCeAutoloader(HskFullGameplay game, Map map,
        HskFixtureFootprint<IntVec3> footprint, List<Thing> created)
    {
        var loaderType = AccessTools.TypeByName("CombatExtended.Building_AutoloaderCE");
        if (loaderType == null) return;
        var buildings = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.category == ThingCategory.Building &&
            d.CanHaveFaction && d.building != null).OrderBy(d => d.defName, StringComparer.Ordinal).ToArray();
        var loader = buildings.FirstOrDefault(d => loaderType.IsAssignableFrom(d.thingClass));
        if (loader == null) return;
        var ce = loaderType.Assembly;
        var ammoType = ce.GetType("CombatExtended.CompAmmoUser", true);
        var turretType = ce.GetType("CombatExtended.Building_TurretGunCE", true);
        var ammoProps = ce.GetType("CombatExtended.CompProperties_AmmoUser", true);
        var ammoSet = AccessTools.Field(ammoProps, "ammoSet");
        object Set(ThingDef def) => def?.comps?.FirstOrDefault(ammoProps.IsInstanceOfType) is { } comp ? ammoSet.GetValue(comp) : null;
        var set = Set(loader);
        if (set == null) return;
        var graphicsType = ce.GetType("CombatExtended.ModExtension_AutoLoaderGraphics", true);
        var graphics = loader.modExtensions?.FirstOrDefault(graphicsType.IsInstanceOfType);
        bool Allowed(ThingDef def) => graphics == null ||
            AccessTools.Field(graphicsType, "allowedTurrets").GetValue(graphics) is IEnumerable<string> defs && defs.Contains(def.defName) ||
            AccessTools.Field(graphicsType, "allowedTurretTags").GetValue(graphics) is IEnumerable<string> tags &&
            def.building.buildingTags != null && tags.Intersect(def.building.buildingTags).Any();
        var turretDef = buildings.FirstOrDefault(d => turretType.IsAssignableFrom(d.thingClass) &&
            ReferenceEquals(Set(d.building.turretGunDef), set) && Allowed(d));
        if (turretDef == null) return;
        var linkList = (IList)AccessTools.Field(set.GetType(), "ammoTypes").GetValue(set);
        if (linkList.Count == 0 || AccessTools.Field(linkList[0].GetType(), "ammo").GetValue(linkList[0]) is not ThingDef ammo)
            return;

        foreach (var cell in CandidateCells(map))
        {
            var rect = GenAdj.OccupiedRect(cell, Rot4.North, loader.Size);
            var adjacent = rect.ExpandedBy(1);
            if (!rect.All(c => Clear(c, map))) continue;
            var neighbor = adjacent.EdgeCells.FirstOrFallback(other =>
            {
                var next = GenAdj.OccupiedRect(other, Rot4.North, turretDef.Size);
                return !next.Any(rect.Contains) && footprint.TryReserve(rect.Concat(next));
            }, IntVec3.Invalid);
            if (!neighbor.IsValid) continue;
            var fixture = SpawnBuilding(map, loader, cell, Faction.OfPlayer, created);
            var turret = SpawnBuilding(map, turretDef, neighbor, Faction.OfPlayer, created);
            if (fixture.GetComp<CompPowerTrader>() is { } power) power.PowerOn = true;
            var source = fixture.AllComps.First(ammoType.IsInstanceOfType);
            var target = AccessTools.Property(turretType, "CompAmmo").GetValue(turret);
            var reset = AccessTools.Method(ammoType, "ResetAmmoCount");
            reset.Invoke(source, new object[] { ammo });
            reset.Invoke(target, new object[] { ammo });
            AccessTools.Property(ammoType, "CurMagCount").SetValue(target, 0);
            game.ExtraFixtures.Add("ce-autoloader", fixture);
            game.ExtraFixtures.Add("ce-autoloader-turret", turret);
            game.ExtraIds.Add(fixture.thingIDNumber);
            game.ExtraIds.Add(turret.thingIDNumber);
            return;
        }
    }
}

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private Prepared PrepareAutoloader(bool reload)
        {
            if (OrderFixture("ce-autoloader") is not Building loader ||
                OrderFixture("ce-autoloader-turret") is not Building turret)
                return Prepared.Skip("no-active-compatible-ce-autoloader");
            var type = Ce("Building_AutoloaderCE");
            var command = Command(type, reload ? "<GetGizmos>b__32_5" : "<GetGizmos>b__32_0");
            Action Control() => loader.GetGizmos().OfType<Command_Action>()
                .FirstOrDefault(c => c.action?.Method == command && !c.Disabled)?.action;
            if (Control() == null) return Prepared.Skip("ce-autoloader-control-unavailable");
            if (reload)
            {
                if (!(bool)Property(loader, "shouldBeOn")) return Prepared.Skip("fixture-autoloader-not-ready");
                string Read() => ReferenceEquals(Field(loader, "TargetTurret"), turret) &&
                    (int)Field(loader, "ticksToCompleteInitial") > 0 ? "ready-to-reload" : "missing-autoloader-order";
                return new Prepared(new Queue<Step>(new[]
                {
                    new Step(players[1], loader, command, Control, Read, "ready-to-reload"),
                    SessionFixtureStep(0, SessionFixtureAction.RetireCeAutoloader,
                        () => (!loader.Spawned && !turret.Spawned).ToString(), "True"),
                }), loader.thingIDNumber);
            }
            string State() => Field(loader, "shouldReplaceAmmo").ToString();
            string before = State();
            return new Prepared(new Queue<Step>(new[]
            {
                new Step(players[1], loader, command, Control, State, (!bool.Parse(before)).ToString()),
                new Step(players[0], loader, command, Control, State, before),
            }), loader.thingIDNumber);
        }
    }
}
