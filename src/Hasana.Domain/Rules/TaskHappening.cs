using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>Something that happened to a task and may start Rules, with what it was about.</summary>
/// <param name="ProjectId">The project the task was added to or moved in; null for what happens to the task itself.</param>
public readonly record struct TaskHappening(RuleTriggerKind Kind, long? ProjectId = null, long? SectionId = null, WorkStatus? Status = null)
{
    /// <summary>The id of the person the task was assigned to, newly has something to do on or came back to.</summary>
    public long? PersonId { get; init; }

    /// <summary>The id of the team the task was assigned to, or in whose Intake it landed.</summary>
    public long? TeamId { get; init; }

    /// <summary>The id of the Custom field whose value changed.</summary>
    public long? FieldId { get; init; }

    /// <summary>The id of the option the field got; null for none.</summary>
    public long? OptionId { get; init; }

    /// <summary>The id of the Tag the task got or lost.</summary>
    public long? TagId { get; init; }

    /// <summary>The id of the Form that made the task or was filled in on it.</summary>
    public long? FormId { get; init; }

    /// <summary>The date that changed.</summary>
    public RuleDate? Date { get; init; }

    /// <summary>Whether the value of the field or date was <see cref="RuleTriggerChoice.Set" />, <see cref="RuleTriggerChoice.Changed" /> or <see cref="RuleTriggerChoice.Cleared" />, which of <see cref="RuleHolder.LANDINGS" /> brought the task to the Intake, or whether it became the person's by being <see cref="RuleTriggerChoice.Assigned" /> or <see cref="RuleTriggerChoice.Asked" />.</summary>
    public RuleTriggerChoice? Change { get; init; }
}
