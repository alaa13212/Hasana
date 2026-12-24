using Hasana.Domain.Comments;

namespace Hasana.Server.Client.Navigation;

/// <summary>The tasks and projects a person opened last in this browser, kept as ids alone and apart for each person.</summary>
public interface IRecentItems
{
    /// <summary>What the person with <paramref name="personId" /> opened, the latest first; at most as many as the Command palette lists.</summary>
    Task<IReadOnlyList<MentionLink>> ReadAsync(long personId);

    /// <summary>Puts <paramref name="opened" /> first among what the person with <paramref name="personId" /> opened.</summary>
    Task AddAsync(long personId, MentionLink opened);
}
