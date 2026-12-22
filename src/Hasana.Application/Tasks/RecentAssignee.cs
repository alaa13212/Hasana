namespace Hasana.Application.Tasks;

/// <summary>A person the caller recently assigned a task to, with the team assigning them a task places it in.</summary>
public sealed record RecentAssignee(long PersonId, long TeamId);
