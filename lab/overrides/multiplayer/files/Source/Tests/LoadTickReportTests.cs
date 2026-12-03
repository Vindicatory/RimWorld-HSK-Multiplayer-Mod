using Multiplayer.Client.Desyncs;

namespace Multiplayer.Tests;

public class LoadTickReportTests
{
    [Test]
    public void ReorderingKeepsMembershipButChangesOrder()
    {
        var host = LoadTickReport.Fingerprint([15798, 15800, 15802]);
        var client = LoadTickReport.Fingerprint([15798, 15802, 15800]);

        Assert.That(client.Count, Is.EqualTo(host.Count));
        Assert.That(client.Membership, Is.EqualTo(host.Membership));
        Assert.That(client.Order, Is.Not.EqualTo(host.Order));
    }

    [Test]
    public void DifferentThingsChangeMembershipEvenWhenTheCountMatches()
    {
        var host = LoadTickReport.Fingerprint([15798, 15800, 15802]);
        var client = LoadTickReport.Fingerprint([15798, 15802, 15808]);

        Assert.That(client.Count, Is.EqualTo(host.Count));
        Assert.That(client.Membership, Is.Not.EqualTo(host.Membership));
    }

    [Test]
    public void ReportContainsEachMapInIdOrderAndOmitsAnEmptySection()
    {
        Assert.That(LoadTickReport.Format(null!), Is.Empty);
        var maps = new Dictionary<int, string> { [8] = "Map eight", [3] = "Map three" };
        Assert.That(LoadTickReport.Format(maps), Does.EndWith("Map three\nMap eight"));
    }
}
