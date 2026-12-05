using System.Collections;
using System.Collections.Generic;
using Multiplayer.Client.Patches;
using Verse;
using RimWorld;

namespace Multiplayer.Tests
{
    public class CommandReplayTests
    {
        [Test]
        public void ArchitectCategoryWritesTheCompleteBuildOrder()
        {
            var def = new object();
            var build = new ArchitectSense.Designator_SubCategoryItem(def) { placingRot = 3, stuffDef = new object(), sourcePrecept = new object() };
            var copy = (Designator_Build)HskCommandReplay.ForWire(build);
            Assert.That(copy.GetType(), Is.EqualTo(typeof(Designator_Build)));
            Assert.That((copy.PlacingDef, copy.placingRot, copy.stuffDef, copy.sourcePrecept),
                Is.EqualTo((def, 3, build.stuffDef, build.sourcePrecept)));
            Assert.That(HskCommandReplay.ForWire(copy), Is.SameAs(copy));
        }

        [Test]
        public void PersonalLoadoutsResolveAgainstTheReceivingPawnsAssignment()
        {
            var owner = new Pawn();
            object[] host = { new object() }, client = { new object() };
            var assigned = new Hashtable { [owner] = host };
            object Personal(object multi) => ((object[])multi)[0];
            var key = HskLoadoutOwnerKey.Identify(host[0], assigned, Personal);
            Assert.That(key.Owner, Is.SameAs(owner));
            Assert.That(HskLoadoutOwnerKey.Part(key.Kind, client, Personal), Is.SameAs(client[0]));
            var composite = HskLoadoutOwnerKey.Identify(host, assigned, Personal);
            Assert.That(HskLoadoutOwnerKey.Part(composite.Kind, client, Personal), Is.SameAs(client));
            Assert.That(HskLoadoutOwnerKey.Identify(new object(), assigned, Personal).Owner, Is.Null);
            Assert.That(HskLoadoutOwnerKey.Part(key.Kind, null, Personal), Is.Null);
        }

        [Test]
        public void RelationshipThoughtsCanReenterTheSharedRoster()
        {
            var live = new List<Pawn> { new(), new() };
            int visited = 0;
            foreach (var pawn in HskCommandReplay.RelationRoster.Snapshot(live))
            {
                live.Clear();
                visited++;
            }
            Assert.That(visited, Is.EqualTo(2));
        }
    }
}

namespace RimWorld
{
    internal class Designator_Build(object definition) : Designator
    {
        public object PlacingDef => definition;
        public int placingRot;
        public object stuffDef, sourcePrecept;
    }
    internal class PawnDiedOrDownedThoughtsUtility { }
    internal class PawnsFinder { }
}

namespace ArchitectSense
{
    internal sealed class Designator_SubCategoryItem(object def) : Designator_Build(def) { }
}
