using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>An Appreciation as it is read: the id of the task, the person who gave it, what it plays, and the assignee it thanks, if any.</summary>
public sealed record GivenAppreciation(long TaskId, long PersonId, string Name, Celebration Celebration, long? ThankedPersonId, string? ThankedName);
