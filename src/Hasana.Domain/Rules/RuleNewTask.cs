using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>A task or subtask that a <see cref="Rule" /> makes, assigned to a person, sent to a team's Intake, or neither.</summary>
/// <param name="Name">Its name, in which <see cref="TASK_NAME_PLACE" /> stands for the name of the task that started the Rule.</param>
/// <param name="Due">The day it is due, counted from the day the Rule runs; null for none.</param>
public sealed record RuleNewTask(string Name, long? PersonId, long? TeamId, RuleDay? Due)
{
    /// <summary>What stands in <see cref="Name" /> for the name of the task that started the Rule.</summary>
    public const string TASK_NAME_PLACE = "{task}";

    /// <summary>The id of the Template role whose filler it is assigned to; null for none.</summary>
    public long? RoleId { get; init; }

    /// <summary>Whether it has a name, at most one assignee and a due day that is not in the past.</summary>
    public bool IsComplete => !string.IsNullOrWhiteSpace(Name) && Name.Length <= TaskItem.MAX_NAME_LENGTH && new[] { PersonId, TeamId, RoleId }.Count(id => id is not null) <= 1 && Due is not ({ IsValid: false } or { Offset: < 0 });

    /// <summary>Its name when the task called <paramref name="taskName" /> starts the Rule, which may be longer than a task's name may be.</summary>
    public string NameFor(string taskName) => Name.Replace(TASK_NAME_PLACE, taskName, StringComparison.Ordinal).Trim();
}
