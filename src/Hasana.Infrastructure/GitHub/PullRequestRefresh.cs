namespace Hasana.Infrastructure.GitHub;

/// <summary>A queued read of a task's pull requests.</summary>
internal sealed record PullRequestRefresh(long TaskId);
