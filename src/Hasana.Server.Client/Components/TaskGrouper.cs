using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>Parts the tasks of a section into groups by <paramref name="grouping" />, named in words of <paramref name="localizer" />.</summary>
internal sealed class TaskGrouper(TaskGrouping grouping, IStringLocalizer<Strings> localizer)
{
    private const string NONE_KEY = "none";
    private const string MONTH_KEY_FORMAT = "yyyy-MM";
    private const int ONE_HOUR = Duration.SECONDS_IN_HOUR;
    private const int FOUR_HOURS = 4 * Duration.SECONDS_IN_HOUR;
    private const int EIGHT_HOURS = 8 * Duration.SECONDS_IN_HOUR;
    private const int FORTY_HOURS = 40 * Duration.SECONDS_IN_HOUR;

    /// <summary>The project's field that is grouped by, as it was read; null for none.</summary>
    public GroupField? Field { get; init; }

    /// <summary>The organisation's working calendar; null while it is read.</summary>
    public WorkingCalendar? Calendar { get; init; }

    /// <summary>Whether the tasks part into groups now: something is grouped by, and what that needs is read.</summary>
    public bool IsOn => grouping.By switch
    {
        TaskGroupBy.None => false,
        TaskGroupBy.Field => Field is not null && Field.Id == grouping.FieldId && (Field.Kind != CustomFieldKind.Date || Calendar is not null),
        TaskGroupBy.DueDate or TaskGroupBy.CompletedOn => Calendar is not null,
        _ => true,
    };

    /// <summary>The groups of <paramref name="tasks" /> that hold a task, in order, those without a value last; the tasks of each stay in their order.</summary>
    public IReadOnlyList<TaskGroup> GroupsOf(IReadOnlyList<TaskRow> tasks) => tasks
        .Select(task => (Task: task, Place: PlaceOf(task)))
        .GroupBy(placed => placed.Place.Key, (_, placed) => placed.ToList())
        .OrderBy(placed => placed[0].Place.Rank).ThenBy(placed => placed[0].Place.Text, StringComparer.CurrentCultureIgnoreCase).ThenBy(placed => placed[0].Place.Key, StringComparer.Ordinal)
        .Select(placed => new TaskGroup(placed[0].Place.Key, placed[0].Place.Text, placed[0].Place.IsTyped, placed.Select(one => one.Task).ToList()))
        .ToList();

    /// <summary>The key of the group <paramref name="task" /> falls in.</summary>
    public string KeyOf(TaskRow task) => PlaceOf(task).Key;

    private Place PlaceOf(TaskRow task) => grouping.By switch
    {
        TaskGroupBy.Assignee => task.Assignee is { } person ? new Place(person.Id.ToInvariantString(), person.Name, 0) { IsTyped = true } : None("NoAssignee"),
        TaskGroupBy.Status => new Place(task.Status.ToString(), localizer.Name(task.Status), (int)task.Status),
        TaskGroupBy.DueDate => PlaceOf(task.DueDate, "NoDueDate"),
        TaskGroupBy.CompletedOn => PlaceOf(CompletedOn(task), "NotCompleted"),
        _ => PlaceOf(task.Facets.ValueOf(Field!.Id)),
    };

    private Place PlaceOf(TaskRowValue? value) => Field!.Kind switch
    {
        CustomFieldKind.Date => PlaceOf(value?.Date, "NoFieldValue"),
        CustomFieldKind.Duration => value?.Seconds is { } seconds ? PlaceOf(LengthOf(seconds)) : None("NoFieldValue"),
        _ => PlaceOf(value?.OptionId),
    };

    private Place PlaceOf(TaskGroupLength length) => new(length.ToString(), localizer.Name(length), (int)length);

    private Place PlaceOf(long? optionId)
    {
        int index = Field!.Options.ToList().FindIndex(option => option.Id == optionId);
        return index < 0 ? None("NoFieldValue") : new Place(Field.Options[index].Id.ToInvariantString(), Field.Options[index].Name, index) { IsTyped = true };
    }

    private Place PlaceOf(DateOnly? date, string noneKey)
    {
        if (date is not { } day)
            return None(noneKey);

        DateOnly today = Calendar!.Today;
        if (day < today)
        {
            DateOnly month = new(day.Year, day.Month, 1);
            return new Place(month.ToString(MONTH_KEY_FORMAT, CultureInfo.InvariantCulture), month.ToMonthAndYear(), month.DayNumber);
        }

        TaskGroupSpan span = SpanOf(day, today);
        return new Place(span.ToString(), localizer.Name(span), today.DayNumber + (int)span);
    }

    private static TaskGroupLength LengthOf(int seconds) => seconds switch
    {
        <= ONE_HOUR => TaskGroupLength.UpToOneHour,
        <= FOUR_HOURS => TaskGroupLength.UpToFourHours,
        <= EIGHT_HOURS => TaskGroupLength.UpToEightHours,
        <= FORTY_HOURS => TaskGroupLength.UpToFortyHours,
        _ => TaskGroupLength.Longer,
    };

    private TaskGroupSpan SpanOf(DateOnly day, DateOnly today)
    {
        if (day == today)
            return TaskGroupSpan.Today;

        DateOnly endOfWeek = WorkingCalendar.EndOfWeek(Calendar!.StartOfWeek(today));
        if (day <= endOfWeek)
            return TaskGroupSpan.ThisWeek;

        return day <= endOfWeek.AddDays(WorkingCalendar.DAYS_IN_WEEK) ? TaskGroupSpan.NextWeek : TaskGroupSpan.Later;
    }

    /// <summary>The day <paramref name="task" /> was completed, today while its closing is being saved; null while it is open.</summary>
    private DateOnly? CompletedOn(TaskRow task)
    {
        if (!task.Status.IsClosed())
            return null;

        return task.ClosedAt is { } closedAt ? Calendar!.DayOf(closedAt) : Calendar!.Today;
    }

    private Place None(string nameKey) => new(NONE_KEY, localizer[nameKey], int.MaxValue);

    /// <summary>The group a task falls in: its key, the words that name it and where it stands among the others.</summary>
    private readonly record struct Place(string Key, string Text, int Rank)
    {
        /// <summary>Whether a person typed the words.</summary>
        public bool IsTyped { get; init; }
    }
}
