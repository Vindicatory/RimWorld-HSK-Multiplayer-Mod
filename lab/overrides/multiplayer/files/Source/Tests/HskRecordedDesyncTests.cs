using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class HskRecordedDesyncTests
{
    [TestCase("ShipWreckLanded", true, true, false, true)]
    [TestCase("DropPodLanded", true, true, false, true)]
    [TestCase("ShipWreckLanded", false, true, false, false)]
    [TestCase("ShipWreckLanded", true, false, false, false)]
    [TestCase("ShipWreckLanded", true, true, true, false)]
    [TestCase("OtherBuilding", true, true, false, false)]
    public void OnlyTheTwoUnclaimableHskWrecksBypassFactionAndGodMode(string defName, bool wreck, bool deconstructible,
        bool claimable, bool expected)
    {
        Assert.That(HskRecordedDesyncFixes.AllowsWreckSalvage(defName, wreck, deconstructible, claimable),
            Is.EqualTo(expected));
    }
}
