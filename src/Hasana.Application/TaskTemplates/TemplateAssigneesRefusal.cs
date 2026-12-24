using Hasana.Application.Refusals;

namespace Hasana.Application.TaskTemplates;

/// <summary>Why a Task template cannot give tasks to <paramref name="Assignees" />.</summary>
public sealed record TemplateAssigneesRefusal(Refusal Reason, IReadOnlyList<TemplateAssignee> Assignees);
