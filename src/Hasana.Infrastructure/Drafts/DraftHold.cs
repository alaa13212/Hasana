namespace Hasana.Infrastructure.Drafts;

/// <summary>The row that posting a draft holds: a task, a project or a goal; none when what the draft belongs to is gone.</summary>
internal readonly record struct DraftHold(long? TaskId = null, long? ProjectId = null, long? GoalId = null);
