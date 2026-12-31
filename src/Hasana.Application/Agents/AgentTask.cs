using Hasana.Domain.Tasks;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>
///     A task as an agent reads it. <c>Description</c> is its Markdown, with each Mention a link to its item named as the agent's person
///     may read it now: the item's name, or "Private task" and the like, the address kept only where the person may change the task.
///     <c>update_task</c> sends the description back as the one it replaces.
/// </summary>
public sealed record AgentTask(
    long Id,
    string Name,
    string Description,
    WorkStatus Status,
    string? StatusName,
    long? ParentId,
    string? Assignee,
    string? AssigneeTeam,
    string? Requester,
    DateOnly? DueDate,
    DateOnly? StartDate,
    DateOnly? RequestedDate,
    bool CanEdit,
    IReadOnlyList<AgentDependency> BlockingTasks,
    IReadOnlyList<AgentDependency> BlockedTasks,
    IReadOnlyList<AgentHome> Homes,
    IReadOnlyList<AgentNamed> Tags,
    IReadOnlyList<AgentFieldValue> Fields,
    AgentSubtasks Subtasks,
    IReadOnlyList<AgentAttachment> Attachments,
    IReadOnlyList<AgentDeliverable> Review,
    AgentPage<AgentComment> Comments,
    AgentRelatedTasks RelatedTasks,
    AgentRepeat? Repeat = null,
    bool IsMilestone = false,
    AgentLikes? Likes = null,
    IReadOnlyList<AgentAppreciation>? Appreciations = null,
    IReadOnlyList<AgentDecisionRequest>? DecisionRequests = null,
    AgentExpectedDeliverables? ExpectedDeliverables = null);
