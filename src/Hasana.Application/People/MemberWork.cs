namespace Hasana.Application.People;

/// <summary>How many open tasks a member of a team has, in any team, that the reader may read, and how many of them are late.</summary>
public sealed record MemberWork(long PersonId, int OpenCount, int LateCount);
