using Hasana.Application.Projects;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>A project's sections and Done group with the tasks of each in the order of their groups, and those groups.</summary>
internal sealed class GroupedSections
{
    private readonly TaskGrouper _grouper;
    private readonly Dictionary<IReadOnlyList<TaskRow>, IReadOnlyList<TaskGroup>> _groups = new(ReferenceEqualityComparer.Instance);

    /// <summary>The sections with the tasks they show, and the Done group's.</summary>
    public DoneSplit Split { get; }

    public GroupedSections(DoneSplit split, TaskGrouper grouper)
    {
        _grouper = grouper;
        Split = grouper.IsOn ? new DoneSplit(split.Sections.Select(section => section.Holding(Arranged(section.Tasks))).ToList(), Arranged(split.Done)) : split;
    }

    /// <summary>The groups of <paramref name="tasks" />, those of a section or the Done group of <see cref="Split" />; null when nothing is grouped by.</summary>
    public IReadOnlyList<TaskGroup>? GroupsOf(IReadOnlyList<TaskRow> tasks) => _groups.GetValueOrDefault(tasks);

    /// <summary>The key of the group <paramref name="task" /> falls in; null when nothing is grouped by.</summary>
    public string? KeyOf(TaskRow task) => _grouper.IsOn ? _grouper.KeyOf(task) : null;

    private IReadOnlyList<TaskRow> Arranged(IReadOnlyList<TaskRow> tasks)
    {
        IReadOnlyList<TaskGroup> groups = _grouper.GroupsOf(tasks);
        List<TaskRow> arranged = groups.SelectMany(group => group.Tasks).ToList();
        _groups[arranged] = groups;
        return arranged;
    }
}
