using Multiplayer.Client.Patches;

namespace Multiplayer.Tests;

public class HskPlacementRetryTests
{
    [Test]
    public void NearbyPlacementSkipsRejectedCellsAndPreservesTheOriginalValidator()
    {
        var attempts = new List<int>();
        bool Place(int cell, out int result)
        {
            attempts.Add(cell);
            result = cell;
            return cell == 4;
        }
        bool Find(Predicate<int> allowed, out int cell)
        {
            cell = new[] { 1, 2, 3, 4 }.FirstOrDefault(candidate => allowed(candidate));
            return cell != 0;
        }

        Assert.That(HskPlacementRetry.TryOtherCells<int, int>(1, () => true, cell => cell != 2, Place, Find, out var result), Is.True);
        Assert.That(result, Is.EqualTo(4));
        Assert.That(attempts, Is.EqualTo(new[] { 3, 4 }));
    }

    [TestCase(false, false, 1, 1)]
    [TestCase(true, true, 1, 0)]
    [TestCase(true, false, 8, 8)]
    public void PlacementStopsAfterPartialProgressRepeatedCellsOrTheSearchLimit(
        bool canRetry, bool repeat, int expectedSearches, int expectedAttempts)
    {
        int searches = 0;
        int attempts = 0;
        bool Place(int cell, out int result)
        {
            attempts++;
            result = 0;
            return false;
        }
        bool Find(Predicate<int> allowed, out int cell)
        {
            cell = ++searches + (repeat ? 0 : 1);
            return true;
        }

        Assert.That(HskPlacementRetry.TryOtherCells<int, int>(1, () => canRetry, null, Place, Find, out _), Is.False);
        Assert.That(searches, Is.EqualTo(expectedSearches));
        Assert.That(attempts, Is.EqualTo(expectedAttempts));
    }
}
