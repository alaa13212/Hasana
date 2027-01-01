using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(Hasana.Server.Apis.Tests.LongestFirst))]

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Spreads the classes with a test of many seconds over the first half of the run, so that it does not end on one of them alone, nor begin with all of them at once: most of those
///     seconds they only wait, and leave the processors idle.
/// </summary>
public sealed class LongestFirst : ITestCollectionOrderer
{
    private static readonly string[] LONGEST =
    [
        nameof(HostileTextTests), nameof(SlowGrammarTests), nameof(ReviewReminderQueryTests), nameof(TangledTextTests), nameof(LiveUpdateRetryTests), nameof(ObjectStorageCollection),
        nameof(OrganisationBrandingTests), nameof(SlowProviderTests), nameof(MentionRelateTests), nameof(LiveUpdateChurnTests),
    ];

    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections) where TTestCollection : ITestCollection =>
        testCollections.Select((collection, place) => (Collection: collection, Place: SpreadPlaceOf(collection, testCollections.Count) ?? place))
            .OrderBy(placed => placed.Place).Select(placed => placed.Collection).ToList();

    /// <summary>The place among <paramref name="count" /> that one of the longest collections is moved to; null for any other.</summary>
    private static double? SpreadPlaceOf(ITestCollection collection, int count)
    {
        int rank = Array.FindIndex(LONGEST, name => collection.TestCollectionDisplayName.Contains($".{name} ", StringComparison.Ordinal) || collection.TestCollectionClassName?.EndsWith(name, StringComparison.Ordinal) == true);
        return rank < 0 ? null : (double)rank * count / (2 * LONGEST.Length);
    }
}
