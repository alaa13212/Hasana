namespace Hasana.Application.People;

/// <summary>Where a person's page lives.</summary>
public static class PersonLink
{
    /// <summary>The path of the workspace's list of people, which a person's page extends with their id.</summary>
    public const string ROOT = "/people";

    /// <summary>The path of a person's page.</summary>
    public static string PathOf(long personId) => $"{ROOT}/{personId}";
}
