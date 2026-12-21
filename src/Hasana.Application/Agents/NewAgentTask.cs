namespace Hasana.Application.Agents;

/// <summary>What an agent creating a task asks; <c>RequestToTeamId</c> asks that team for the work, so the task waits in its Intake; <c>DueDate</c> and <c>StartDate</c> plan its dates, <c>Repeat</c> makes it repeat from its Due date, and <c>IsMilestone</c> marks it a Milestone of its Delivery project, whose <c>DueDate</c> is then a plain date.</summary>
public sealed record NewAgentTask(long ProjectId, string Name, long? SectionId = null, string? Description = null, long? RequestToTeamId = null, IReadOnlyList<AgentFile>? Files = null, IReadOnlyList<AgentLink>? Links = null, DateOnly? DueDate = null, DateOnly? StartDate = null, AgentRepeat? Repeat = null, bool IsMilestone = false);
