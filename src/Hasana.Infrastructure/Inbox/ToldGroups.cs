using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     The Inbox items a delivery may change: those in the Inbox groups with <paramref name="GroupKeys" /> of the people with <paramref name="RecipientIds" />, and those of
///     <paramref name="Earlier" /> and those with <see cref="ReplacedIds" />.
/// </summary>
internal readonly record struct ToldGroups(long[] RecipientIds, string[] GroupKeys, EarlierItems Earlier)
{
    /// <summary>The ids of the items that what is told may take the place of.</summary>
    public long[] ReplacedIds { get; init; } = [];

    /// <summary>The items in the groups of <paramref name="keys" />, with those of <paramref name="earlier" />.</summary>
    public static ToldGroups Of(IReadOnlyDictionary<PersonalNotice, InboxGroupKey> keys, EarlierItems earlier) =>
        new(keys.Keys.Select(notice => notice.RecipientId).Distinct().ToArray(), keys.Values.Select(key => key.ToString()).Distinct().ToArray(), earlier);
}

/// <summary>The Inbox items about the tasks with <paramref name="TaskIds" /> that tell of the change <paramref name="CauseId" /> names; none when it is null.</summary>
internal readonly record struct EarlierItems(Guid? CauseId, long[] TaskIds);
