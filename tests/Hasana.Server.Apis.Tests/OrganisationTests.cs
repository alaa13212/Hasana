namespace Hasana.Server.Apis.Tests;

/// <summary>The tests that set up the install or change what holds for the whole organisation. They run one after another, once every other test has ended, and each finds the database empty.</summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class OrganisationTests
{
    /// <summary>Whether the running test is one of these.</summary>
    internal static bool IsRunning => TestContext.Current.TestCollection?.TestCollectionDisplayName == typeof(OrganisationTests).FullName
                                      || TestContext.Current.TestCollection?.TestCollectionClassName == typeof(OrganisationTests).FullName;
}
