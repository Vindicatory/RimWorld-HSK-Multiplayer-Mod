using NUnit.Framework;
using static HskLab.QuicktestWindows;

namespace HskLab.Tests;

public class QuicktestWindowTests
{
    [Test]
    public void TheClientAndHostSplitTheEntireWorkAreaEvenWithAnOddWidthAndTaskbarOffset()
    {
        var workArea = new Bounds(40, 32, 1921, 1040);
        var client = Half(workArea, rightHalf: false);
        var host = Half(workArea, rightHalf: true);

        Assert.That(client, Is.EqualTo(new Bounds(40, 32, 980, 1040)));
        Assert.That(host, Is.EqualTo(new Bounds(980, 32, 1921, 1040)));
    }

    [Test]
    public void InvisibleResizeHandlesExtendOutsideTheRequestedVisibleHalf()
    {
        var desired = new Bounds(960, 32, 1920, 1040);
        var outer = new Bounds(100, 100, 1220, 868);
        var visible = new Bounds(107, 100, 1213, 861);

        Assert.That(WithResizeBorders(desired, outer, visible),
            Is.EqualTo(new Bounds(953, 32, 1927, 1047)));
    }

    [Test]
    public void PreservesTheExactProcessIdentityFromTheCurrentLaunch()
    {
        var identity = ReadIdentity("123-45-6 4824 638996823234599224\r\n", "123-45-6");
        Assert.That(identity, Is.Not.Null);
        Assert.That(identity.Id, Is.EqualTo(4824));
        Assert.That(identity.StartTicks, Is.EqualTo(638996823234599224));
    }

    [TestCase("123-45-60 4824 638996823234599224")]
    [TestCase("123-45-6 4824")]
    [TestCase("123-45-6 0 638996823234599224")]
    [TestCase("123-45-6 4824 bad")]
    public void IgnoresStaleOrInvalidProcessRecords(string record)
    {
        Assert.That(ReadIdentity(record, "123-45-6"), Is.Null);
    }
}
