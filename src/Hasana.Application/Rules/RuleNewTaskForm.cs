using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>A task or subtask a Rule makes, as it is chosen.</summary>
public sealed class RuleNewTaskForm
{
    /// <summary>Its name, in which <see cref="RuleNewTask.TASK_NAME_PLACE" /> stands for the name of the task that started the Rule.</summary>
    [MaxTextLength(Refusal.MissingTaskName, TaskItem.MAX_NAME_LENGTH)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The person it is assigned to; null for a team and for nobody.</summary>
    public long? PersonId { get; set; }

    /// <summary>Whether the person was chosen since the Rule was read, the same one again too: they are then assigned in the team they are in now.</summary>
    public bool IsPersonChosen { get; set; }

    /// <summary>The team whose Intake it goes to; null for a person and for nobody.</summary>
    public long? TeamId { get; set; }

    /// <summary>The Template role whose filler it is assigned to; null for none.</summary>
    public long? RoleId { get; set; }

    /// <summary>The day it is due, counted from the day the Rule runs; null for none.</summary>
    public RuleDay? Due { get; set; }

    /// <summary>The task as chosen.</summary>
    public RuleNewTask ToTask() => new(Name.Trim(), PersonId, TeamId, Due) { RoleId = RoleId };

    /// <summary>A task with the same answers that can be changed on its own.</summary>
    public RuleNewTaskForm Copy() => (RuleNewTaskForm)MemberwiseClone();

    /// <summary>The answers of <paramref name="task" />, to be changed.</summary>
    public static RuleNewTaskForm From(RuleNewTask task) => new() { Name = task.Name, PersonId = task.PersonId, TeamId = task.TeamId, RoleId = task.RoleId, Due = task.Due };
}
