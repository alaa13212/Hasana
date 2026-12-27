using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Timelines;

/// <summary>The tasks a Timeline or a Calendar view shows of <paramref name="detail" />, each of the project's own with what the reader may do to its dates and the name of its parent as far as they were read, and each expanded one, dated or not, followed by its subtasks.</summary>
public sealed class TimelineTasks(ProjectDetail detail)
{
    private readonly Dictionary<long, TaskDateRights> _rights = detail.DateRights.ToDictionary(right => right.TaskId);
    private readonly Dictionary<long, ParentTask> _parents = detail.Parents.ToDictionary(parent => parent.TaskId);

    /// <summary>The project's own tasks and the subtasks expanded that have a Due date, in the project's order.</summary>
    public IEnumerable<TimelineTask> Dated => All.Where(task => task.IsDated);

    /// <summary>Those with no Due date, in the project's order, which wait in the Unscheduled panel or list of a Timeline or a Calendar view.</summary>
    public IEnumerable<TimelineTask> Unscheduled => All.Where(task => !task.IsDated);

    /// <summary>The tasks of other projects that block one shown, each with the name of the one that shows it to the reader.</summary>
    public IEnumerable<TimelineTask> Outside => detail.Dependencies.OutsideTasks
        .Select(row => new TimelineTask(row) { IsOutside = true, ProjectName = detail.Dependencies.OutsideProjectNames.GetValueOrDefault(row.Id) });

    private IEnumerable<TimelineTask> All => detail.Sections.SelectMany(In);

    /// <summary>The tasks of <paramref name="section" /> in order, dated or not.</summary>
    public IEnumerable<TimelineTask> In(SectionView section) => section.Tasks.SelectMany(WithSubtasks);

    /// <summary><paramref name="row" /> with what the reader may do to its dates and the name of its parent.</summary>
    private TimelineTask Of(TaskRow row) => new(row, _rights.GetValueOrDefault(row.Id)) { ParentName = detail.ParentNames.GetValueOrDefault(row.Id) };

    private IEnumerable<TimelineTask> WithSubtasks(TaskRow row)
    {
        if (!_parents.TryGetValue(row.Id, out ParentTask? parent))
            return [Of(row)];

        return [Of(row) with { Parent = parent }, .. (parent.IsExpanded ? parent.Subtasks : []).Select(subtask => Of(subtask) with { ParentName = row.Name, IsUnderParent = row.DueDate is not null })];
    }
}
