using Hasana.Application.Tasks;

namespace Hasana.Application.People;

/// <summary>The open tasks of a person's page that are due in one span of time.</summary>
public sealed record PersonTaskGroup(PersonTaskGroupKind Kind, IReadOnlyList<PersonTaskRow> Rows)
{
    /// <summary>The groups of <paramref name="open" /> that hold a task, the soonest due first, each in the order given; <paramref name="endOfWeek" /> is the last day of the current week.</summary>
    public static IReadOnlyList<PersonTaskGroup> ListOf(IEnumerable<PersonTaskRow> open, DateOnly endOfWeek) =>
        open.GroupBy(row => KindOf(row.Task, endOfWeek)).OrderBy(group => group.Key).Select(group => new PersonTaskGroup(group.Key, group.ToList())).ToList();

    /// <summary>The group with its tasks in order of Due date, those of one day in the order they stood.</summary>
    public PersonTaskGroup ByDueDate() => this with { Rows = Rows.OrderBy(row => row.Task.DueDate).ToList() };

    /// <summary>The group with <paramref name="rows" /> in place of its own.</summary>
    public PersonTaskGroup Holding(IReadOnlyList<PersonTaskRow> rows) => this with { Rows = rows };

    private static PersonTaskGroupKind KindOf(TaskRow task, DateOnly endOfWeek)
    {
        if (task.DueDate is not { } due)
            return PersonTaskGroupKind.NoDueDate;

        if (task.IsLate)
            return PersonTaskGroupKind.Overdue;

        return due <= endOfWeek ? PersonTaskGroupKind.ThisWeek : PersonTaskGroupKind.Later;
    }
}
