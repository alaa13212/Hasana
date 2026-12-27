namespace Hasana.Infrastructure.Tasks;

/// <summary>What new tasks of the team with <paramref name="TeamId" /> have from the start: their assignee and their Due date, each null for none.</summary>
internal sealed record GivenAtStart(long TeamId, long? AssigneeId, DateOnly? DueDate);
