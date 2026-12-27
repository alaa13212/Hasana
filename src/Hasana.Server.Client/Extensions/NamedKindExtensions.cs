using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>How a picker shows each sort of thing it picks.</summary>
internal static class NamedKindExtensions
{
    /// <summary>The key of the words that ask for one of <paramref name="kind" /> to search for.</summary>
    public static string SearchLabel(this NamedKind kind) => kind switch
    {
        NamedKind.Person => "FindPerson",
        NamedKind.Team => "FindTeam",
        NamedKind.Project => "FindProjectToPick",
        NamedKind.Portfolio => "FindPortfolio",
        _ => "FindTask",
    };

    /// <summary>The icon that stands for <paramref name="kind" />.</summary>
    public static IconName Icon(this NamedKind kind) => kind switch
    {
        NamedKind.Person => IconName.Person,
        NamedKind.Team => IconName.Teams,
        NamedKind.Project => IconName.Projects,
        NamedKind.Portfolio => IconName.Portfolio,
        _ => IconName.Check,
    };
}
