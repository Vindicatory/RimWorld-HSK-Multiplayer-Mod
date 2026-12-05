using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Multiplayer.Client;

internal static partial class HskCommandScenarios
{
    private sealed partial class Run
    {
        private static readonly string[] guestFields =
        {
            "guestArea_int", "shoppingArea_int", "makeFriends", "entertain", "sentAway", "rescued", "wasDowned",
        };

        private static readonly string[] visitorMapFields =
        {
            "defaultMakeFriends", "defaultEntertain", "guestsAreWelcome", "askForSafety", "defaultAreaRestriction",
            "defaultAreaShopping", "refuseGuestsUntilWeHaveBeds", "guestsCanTakeFoodForFree", "drugPolicy",
        };

        private static IEnumerable<(string Name, Func<Run, Prepared> Prepare)> HospitalityCases()
        {
            foreach (var name in guestFields)
                yield return ($"hospitality-guest-{name}", run => run.PrepareGuestField(name, true));
            foreach (var name in visitorMapFields)
                yield return ($"hospitality-map-{name}", run => run.PrepareGuestField(name, false));
            yield return ("hospitality-guest-defaults", run => run.PrepareGuestDefaults());
            yield return ("hospitality-recruit-guest", run => run.PrepareRecruitGuest());
            yield return ("hospitality-send-guests-home", run => run.PrepareSendGuestsHome());
            yield return ("hospitality-bed-fee", run => run.PrepareHospitalityFee());
            yield return ("hospitality-swap-guest-bed", run => run.PrepareHospitalitySwap());
            yield return ("hospitality-vending-price", run => run.PrepareVending(false));
            yield return ("hospitality-vending-toggle", run => run.PrepareVending(true));
        }

        private static Type Hospitality(string name) => AccessTools.TypeByName("Hospitality." + name);
        private Pawn FixtureGuest(int index) => OrderFixture($"hospitality-guest-{index}") as Pawn;
        private object VisitorMap => Hospitality("Hospitality_MapComponent") is { } type ? map.GetComponent(type) : null;
        private static ThingComp GuestComp(Pawn guest) => guest?.AllComps.FirstOrDefault(Hospitality("CompGuest").IsInstanceOfType);

        private static string ValueKey(object value) => value switch
        {
            null => "none",
            Area area => $"area-{area.ID}",
            DrugPolicy policy => $"policy-{policy.id}",
            _ => value.ToString(),
        };

        private Step DirectFieldStep(int actor, object target, string name, object value)
        {
            var field = AccessTools.Field(target.GetType(), name) ?? throw new MissingFieldException(target.GetType().FullName, name);
            return DirectFieldStep(actor, target, field, value);
        }

        private Step DirectFieldStep(int actor, object target, System.Reflection.FieldInfo field, object value)
        {
            var handler = Sync.handlers.OfType<SyncField>().Single(h => IsDirectField(h, field));
            return new Step(players[actor], target, field, () => () => handler.DoSync(target, value),
                () => ValueKey(field.GetValue(target)), ValueKey(value));
        }

        private Prepared PrepareGuestField(string field, bool individual)
        {
            var guest = FixtureGuest(0);
            object target = individual ? GuestComp(guest) : VisitorMap;
            if (target == null) return Prepared.Skip("missing-hospitality-field-fixture");
            var previous = Field(target, field);
            int id = individual ? guest.thingIDNumber : map.uniqueID;
            if (field == "drugPolicy")
            {
                var policy = Current.Game.drugPolicyDatabase.AllPolicies.FirstOrDefault(p => p.id != (previous as DrugPolicy)?.id);
                if (policy == null) return Prepared.Skip("no-second-drug-policy");
                var step = DirectFieldStep(1, target, field, policy) with
                {
                    Details = () =>
                    {
                        // Hospitality saves its guest policy separately from the colony policy database.
                        AccessTools.Field(target.GetType(), field).SetValue(target, previous);
                        return "restored-guest-policy";
                    },
                };
                return new Prepared(new Queue<Step>(new[] { step }), id);
            }
            object next = previous is bool enabled ? !enabled : OtherArea(previous as Area);
            if (Equals(previous, next)) return Prepared.Skip("no-alternate-hospitality-value");
            return new Prepared(new Queue<Step>(new[]
            {
                DirectFieldStep(1, target, field, next),
                DirectFieldStep(0, target, field, previous),
            }), id);
        }

        private Area OtherArea(Area current) => map.areaManager.AllAreas.OfType<Area_Allowed>().FirstOrDefault(a => a != current)
            ?? (Area)(current == map.areaManager.Home ? null : map.areaManager.Home);

        private Prepared PrepareGuestDefaults()
        {
            var source = FixtureGuest(0);
            var guests = Enumerable.Range(0, 3).Select(FixtureGuest).Where(p => p != null).ToArray();
            var component = VisitorMap;
            if (component == null || guests.Length != 3 || guests.Any(p => GuestComp(p) == null))
                return Prepared.Skip("no-guest-group-defaults-fixture");
            if (Property(component, "PresentGuests") is not HashSet<Pawn> present || !present.SetEquals(guests))
                return Prepared.Skip("guest-defaults-would-affect-other-visitors");
            var comp = GuestComp(source);
            var fields = new[]
            {
                (Guest: "makeFriends", Map: "defaultMakeFriends", Next: (object)!(bool)Field(component, "defaultMakeFriends")),
                (Guest: "entertain", Map: "defaultEntertain", Next: (object)!(bool)Field(component, "defaultEntertain")),
                (Guest: "guestArea_int", Map: "defaultAreaRestriction", Next: OtherArea(Field(component, "defaultAreaRestriction") as Area)),
                (Guest: "shoppingArea_int", Map: "defaultAreaShopping", Next: OtherArea(Field(component, "defaultAreaShopping") as Area)),
            };
            string Values(IEnumerable<object> values) => string.Join("/", values.Select(ValueKey));
            string Read() => string.Join("|", new[] { Values(fields.Select(f => Field(component, f.Map))) }
                .Concat(guests.Select(p => Values(fields.Select(f => Field(GuestComp(p), f.Guest))))));
            string expected = string.Join("|", Enumerable.Repeat(Values(fields.Select(f => f.Next)), guests.Length + 1));
            var steps = new Queue<Step>(fields.Select(f => DirectFieldStep(1, comp, f.Guest, f.Next)));
            steps.Enqueue(InvokeStep(0, null, Command(Hospitality("ITab_Pawn_Guest"), "SetAllDefaults"), () => new object[] { source },
                Read, expected));
            foreach (var f in fields)
                steps.Enqueue(DirectFieldStep(1, component, f.Map, Field(component, f.Map)));
            return new Prepared(steps, source.thingIDNumber);
        }

        private Prepared PrepareRecruitGuest()
        {
            var guest = FixtureGuest(2);
            var lord = guest?.GetLord();
            if (lord == null || guest.Faction == Faction.OfPlayer) return Prepared.Skip("missing-recruitable-guest");
            var recruit = Command(Hospitality("Utilities.GuestUtility"), "Recruit");
            string Read() => $"{guest.Faction?.IsPlayer}/{lord.ownedPawns.Contains(guest)}/{guest.Spawned}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, null, recruit, () => new object[] { guest, 0, false }, Read, "True/False/True"),
            }), guest.thingIDNumber);
        }

        private Prepared PrepareSendGuestsHome()
        {
            var guest = FixtureGuest(0);
            var lord = guest?.GetLord();
            var other = FixtureGuest(1);
            if (lord == null || other?.GetLord() != lord || GuestComp(guest) == null || GuestComp(other) == null)
                return Prepared.Skip("missing-visiting-lord");
            var tab = Hospitality("ITab_Pawn_Guest");
            string Read() => $"{Field(GuestComp(guest), "sentAway")}/{Field(GuestComp(other), "sentAway")}";
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(0, null, Command(tab, "SendHome"), () => new object[] { lord }, Read, "True/True"),
                DirectFieldStep(1, GuestComp(guest), "sentAway", false),
                DirectFieldStep(0, GuestComp(other), "sentAway", false),
            }), guest.thingIDNumber);
        }

        private Prepared PrepareHospitalityFee()
        {
            if (OrderFixture("hospitality-bed") is not Building_Bed bed) return Prepared.Skip("missing-guest-bed");
            var method = Command(Hospitality("Building_GuestBed"), "SetRentalFee");
            int initial = (int)Field(bed, "rentalFee");
            string Read() => Field(bed, "rentalFee").ToString();
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, bed, method, () => new object[] { 13 }, Read, "13"),
                InvokeStep(0, bed, method, () => new object[] { -1 }, Read, "0"),
                InvokeStep(1, bed, method, () => new object[] { initial }, Read, initial.ToString()),
            }), bed.thingIDNumber);
        }

        private Prepared PrepareHospitalitySwap()
        {
            if (OrderFixture("hospitality-bed") is not Building_Bed bed) return Prepared.Skip("missing-guest-bed");
            var type = Hospitality("Building_GuestBed");
            var method = Command(type, "Swap");
            var position = bed.Position;
            string guestDef = bed.def.defName;
            string ordinaryDef = guestDef.Substring(0, guestDef.Length - "Guest".Length);
            var stuff = bed.Stuff;
            var rotation = bed.Rotation;
            Building_Bed CurrentBed() => position.GetEdifice(map) as Building_Bed;
            string Read()
            {
                var current = CurrentBed();
                return current == null ? "no-bed" : $"{current.def.defName}/{current.Stuff == stuff}/{current.Rotation == rotation}/{current.Faction == Faction.OfPlayer}";
            }
            Step Swap(int actor, string definition) => InvokeStep(actor, null, method, () => new object[] { CurrentBed() },
                Read, $"{definition}/True/True/True") with
            {
                Details = () =>
                {
                    int id = CurrentBed().thingIDNumber;
                    fixtures.ExtraIds.Add(id);
                    return $"replacement={id}";
                },
            };
            return new Prepared(new Queue<Step>(new[] { Swap(1, ordinaryDef), Swap(0, guestDef) }), bed.thingIDNumber);
        }

        private Prepared PrepareVending(bool toggle)
        {
            var type = Hospitality("CompVendingMachine");
            if (OrderFixture("hospitality-vending") is not Building building ||
                building.AllComps.FirstOrDefault(type.IsInstanceOfType) is not { } comp)
                return Prepared.Skip("missing-vending-machine");
            if (toggle)
            {
                var gizmo = comp.CompGetGizmosExtra().OfType<Command_Toggle>().FirstOrDefault();
                if (gizmo == null || gizmo.Disabled) return Prepared.Skip("vending-toggle-unavailable");
                var command = Command(type, "ToggleActive");
                string Read() => Field(comp, "isActive").ToString();
                string before = Read();
                Action Control() => comp.CompGetGizmosExtra().OfType<Command_Toggle>().FirstOrDefault(g => !g.Disabled)?.toggleAction;
                return new Prepared(new Queue<Step>(new[]
                {
                    new Step(players[1], comp, command, Control, Read, (!bool.Parse(before)).ToString()),
                    new Step(players[0], comp, command, Control, Read, before),
                }), building.thingIDNumber);
            }
            var set = Command(type, "SetPrice");
            int initial = (int)Property(comp, "CurrentPrice");
            string Price() => Property(comp, "CurrentPrice").ToString();
            return new Prepared(new Queue<Step>(new[]
            {
                InvokeStep(1, comp, set, () => new object[] { 17 }, Price, "17"),
                InvokeStep(0, comp, set, () => new object[] { -1 }, Price, "0"),
                InvokeStep(1, comp, set, () => new object[] { initial }, Price, initial.ToString()),
            }), building.thingIDNumber);
        }
    }
}
