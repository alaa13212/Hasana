namespace Hasana.Infrastructure.Tasks;

/// <summary>The person wanted on a task of a team, and the team of theirs named with them, if any.</summary>
internal readonly record struct AssigneeWish(long TaskTeamId, long PersonId, long? NamedTeamId = null);
