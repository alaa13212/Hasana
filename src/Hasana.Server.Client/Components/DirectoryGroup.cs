using Hasana.Application.Teams;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>Items of a list of every project or portfolio under one heading: the reader's own, those of others, or a team's.</summary>
/// <param name="Key">What tells the group from the others.</param>
/// <param name="Team">The first item of the team the group is for, which names it; null for a group of the reader's own items or of others.</param>
public sealed record DirectoryGroup<TItem>(string Key, TItem? Team, IReadOnlyList<TItem> Items) where TItem : class, IDirectoryItem
{
    /// <summary>The key of the reader's own items.</summary>
    public const string YOURS = "your";

    /// <summary>The key of the items the reader has nothing to do with.</summary>
    public const string OTHERS = "other";

    /// <summary>The reader's own items of <paramref name="items" />, then the others; a kind with none has no group.</summary>
    public static IReadOnlyList<DirectoryGroup<TItem>> ByReader(IReadOnlyList<TItem> items) =>
        items.GroupBy(item => item.IsYours).OrderByDescending(group => group.Key).Select(group => new DirectoryGroup<TItem>(group.Key ? YOURS : OTHERS, null, group.ToList())).ToList();

    /// <summary>The items of each team, the teams with items of the reader's own first, then by name.</summary>
    public static IReadOnlyList<DirectoryGroup<TItem>> ByTeam(IReadOnlyList<TItem> items) =>
        items.GroupBy(item => item.TeamId)
            .Select(group => new DirectoryGroup<TItem>($"team-{group.Key.ToInvariantString()}", group.First(), group.OrderByDescending(item => item.IsYours).ToList()))
            .OrderByDescending(group => group.Items[0].IsYours)
            .ThenBy(group => group.Team!.TeamName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
