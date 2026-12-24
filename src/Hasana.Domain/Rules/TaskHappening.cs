using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>Something that happened to a task and may start Rules: the project it was added to, the section it moved to or the status it got.</summary>
/// <param name="ProjectId">The project the task was added to or moved in; null for a status.</param>
public readonly record struct TaskHappening(RuleTriggerKind Kind, long? ProjectId = null, long? SectionId = null, WorkStatus? Status = null);
