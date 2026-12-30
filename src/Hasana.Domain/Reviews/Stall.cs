using Hasana.Domain.People;

namespace Hasana.Domain.Reviews;

/// <summary>A review or decision that cannot go on without a deactivated person: that person, and the Author who can ask somebody else, null when the lead of the task's team does in place of a deactivated one.</summary>
public readonly record struct Stall(long PersonId, long? AuthorId)
{
    /// <summary>Who has been told of a stalled review or decision of <paramref name="author" />, null for one not loaded, once whoever is next after <paramref name="told" /> is.</summary>
    public static StallAudience AudienceAfter(StallAudience told, Person? author)
    {
        if (author is { IsDeactivated: true })
            return StallAudience.Leads;

        return told == StallAudience.Nobody ? StallAudience.Author : told;
    }
}
