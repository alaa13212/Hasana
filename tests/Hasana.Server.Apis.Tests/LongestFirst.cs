using Xunit.Sdk;
using Xunit.v3;

[assembly: TestCollectionOrderer(typeof(Hasana.Server.Apis.Tests.LongestFirst))]

namespace Hasana.Server.Apis.Tests;

/// <summary>Starts the classes with a test of many seconds first, so that the run does not end on one of them alone.</summary>
public sealed class LongestFirst : ITestCollectionOrderer
{
    private static readonly string[] LONGEST =
    [
        nameof(HostileTextTests), nameof(SlowGrammarTests), nameof(ReviewReminderQueryTests), nameof(TangledTextTests), nameof(LiveUpdateRetryTests), nameof(ObjectStorageCollection),
        nameof(OrganisationBrandingTests), nameof(SlowProviderTests), nameof(MentionRelateTests), nameof(LiveUpdateChurnTests),
    ];

    public IReadOnlyCollection<TTestCollection> OrderTestCollections<TTestCollection>(IReadOnlyCollection<TTestCollection> testCollections) where TTestCollection : ITestCollection =>
        testCollections.OrderByDescending(collection => IsLong(collection)).ToList();

    private static bool IsLong(ITestCollection collection) =>
        LONGEST.Any(name => collection.TestCollectionDisplayName.Contains($".{name} ", StringComparison.Ordinal) || collection.TestCollectionClassName?.EndsWith(name, StringComparison.Ordinal) == true);
}
