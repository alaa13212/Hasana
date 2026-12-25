using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>An Appreciation as it is read: the id of the task, the person who gave it, what it plays, the assignee it thanks, if any, and whether that person has seen it.</summary>
public sealed record GivenAppreciation(long TaskId, long PersonId, string Name, Celebration Celebration, long? ThankedPersonId, string? ThankedName, bool IsSeen)
{
    /// <summary>Whether it thanks the person with <paramref name="personId" />, who has not seen it.</summary>
    public bool IsUnseenBy(long personId) => ThankedPersonId == personId && !IsSeen;
}
