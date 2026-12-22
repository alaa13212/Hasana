namespace Hasana.Infrastructure.Intake;

/// <summary>One person's open task counts across all teams.</summary>
internal sealed record TaskLoadCounts(long PersonId, int OpenTasks, int DueThisWeek, int InReview);
