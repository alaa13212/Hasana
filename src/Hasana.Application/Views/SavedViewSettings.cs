using System.Text.Json.Serialization;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;

namespace Hasana.Application.Views;

/// <summary>What a page's default holds; a page ignores what it does not show.</summary>
public sealed class SavedViewSettings
{
    [DefinedValue(Refusal.InvalidSavedViewSettings)]
    public ViewLayout Layout { get; set; }

    /// <summary>What a <see cref="ViewLayout.Calendar" /> layout or a team's calendar shows at a time, a month when null; null for any other layout.</summary>
    [DefinedValue(Refusal.InvalidSavedViewSettings)]
    public CalendarSpan? CalendarSpan { get; set; }

    /// <summary>Which tasks a project page or a calendar shows by whether they are completed; null for the page's own default, which on a project goes by its kind and <see cref="Layout" />.</summary>
    public TaskFilter? CompletionFilter { get; set; }

    /// <summary>The days back from now that count as recently completed; null for the Backlog completion window. At least 1.</summary>
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? WindowDays { get; set; }

    public DateOnly? Since { get; set; }

    /// <summary>The filter builder's conditions; null for none. A condition naming something that is gone or that the reader may not read comes back with <see cref="FilterCondition.IsUnavailable" /> set.</summary>
    public FilterGroup? Where { get; set; }

    [DefinedValue(Refusal.InvalidSavedViewSettings)]
    public TaskSort Sort { get; set; }

    public bool IsSortDescending { get; set; }

    /// <summary>The id of the project's Custom field for <see cref="TaskSort.Field" />; one the project no longer lists comes back as the section order.</summary>
    public long? SortFieldId { get; set; }

    /// <summary><see cref="Sort" /> with its direction and field.</summary>
    [JsonIgnore]
    public TaskOrdering Ordering
    {
        get => new TaskOrdering(Sort, IsSortDescending, SortFieldId).Settled;
        set => (Sort, IsSortDescending, SortFieldId) = value;
    }

    /// <summary>Whether the closed tasks gather into one Done group.</summary>
    public bool IsDoneGrouped { get; set; }

    /// <summary>What the tasks are grouped by inside each section.</summary>
    [DefinedValue(Refusal.InvalidSavedViewSettings)]
    public TaskGroupBy GroupBy { get; set; }

    /// <summary>The id of the project's Dropdown, Date or Duration field for <see cref="TaskGroupBy.Field" />; one the project no longer lists comes back as no grouping.</summary>
    public long? GroupFieldId { get; set; }

    /// <summary><see cref="GroupBy" /> with its field.</summary>
    [JsonIgnore]
    public TaskGrouping Grouping
    {
        get => TaskGrouping.Of(GroupBy, GroupFieldId);
        set => (GroupBy, GroupFieldId) = value;
    }

    /// <summary>Whether the tasks show without their Tags.</summary>
    public bool HasTagsHidden { get; set; }

    /// <summary>The ids of the project's Custom fields that the List shows as columns; one the project no longer lists does not come back.</summary>
    [MaxCount(Refusal.InvalidSavedViewSettings, CustomField.MAX_PER_PROJECT)]
    public List<long> FieldIds { get; set; } = [];

    /// <summary>The queue the Inbox opens on; null for the first queue.</summary>
    public InboxQueue? Queue { get; set; }

    /// <summary>What <see cref="Layout" /> shows at a time; null for any but a Calendar.</summary>
    private CalendarSpan? SpanOfLayout => Layout == ViewLayout.Calendar ? CalendarSpan ?? Domain.Views.CalendarSpan.Month : null;

    /// <summary>The settings <paramref name="view" /> holds, its conditions as <paramref name="where" />.</summary>
    public static SavedViewSettings From(SavedView view, FilterGroup? where) => new()
    {
        Layout = view.Layout,
        CalendarSpan = view.CalendarSpan,
        CompletionFilter = view.CompletionFilter,
        WindowDays = view.WindowDays,
        Since = view.Since,
        Where = where,
        Ordering = new TaskOrdering(view.Sort, view.IsSortDescending, view.SortFieldId),
        IsDoneGrouped = view.IsDoneGrouped,
        Grouping = TaskGrouping.Of(view.GroupBy, view.GroupFieldId),
        HasTagsHidden = view.HasTagsHidden,
        FieldIds = [.. view.FieldIds],
        Queue = view.Queue,
    };

    /// <summary>Whether <paramref name="other" /> holds the same as these settings.</summary>
    public bool IsSameAs(SavedViewSettings other) => Layout == other.Layout && CalendarSpan == other.CalendarSpan && IsSameBesidesLayout(other);

    /// <summary>Whether <paramref name="other" /> holds the same as these settings, their layouts and what a Calendar view shows at a time left aside.</summary>
    public bool IsSameBesidesLayout(SavedViewSettings other) =>
        CompletionFilter == other.CompletionFilter && WindowDays == other.WindowDays && Since == other.Since
        && FilterAddress.Write(Where) == FilterAddress.Write(other.Where) && Ordering == other.Ordering
        && IsDoneGrouped == other.IsDoneGrouped && Grouping == other.Grouping && HasTagsHidden == other.HasTagsHidden && FieldIds.ToHashSet().SetEquals(other.FieldIds) && Queue == other.Queue;

    /// <summary>Puts these settings into <paramref name="view" />.</summary>
    public void WriteTo(SavedView view)
    {
        view.Layout = Layout;
        view.CalendarSpan = CalendarSpan;
        view.CompletionFilter = CompletionFilter;
        view.WindowDays = WindowDays;
        view.Since = Since;
        view.FilterText = FilterAddress.Write(Where);
        (view.Sort, view.IsSortDescending, view.SortFieldId) = Ordering;
        view.IsDoneGrouped = IsDoneGrouped;
        (view.GroupBy, view.GroupFieldId) = Grouping;
        view.HasTagsHidden = HasTagsHidden;
        view.FieldIds = FieldIds.Distinct().Order().ToList();
        view.Queue = Queue;
    }

    /// <summary>These settings with only what <paramref name="page" /> offers kept: the others go back to nothing.</summary>
    public SavedViewSettings ForPage(SavedViewPage page) => page switch
    {
        SavedViewPage.Project => new SavedViewSettings
        {
            Layout = Layout,
            CalendarSpan = SpanOfLayout,
            CompletionFilter = CompletionFilter,
            WindowDays = WindowDays,
            Since = Since,
            Where = Where,
            Ordering = Ordering,
            IsDoneGrouped = IsDoneGrouped,
            Grouping = Grouping,
            HasTagsHidden = HasTagsHidden,
            FieldIds = FieldIds,
        },
        SavedViewPage.Intake => new SavedViewSettings { Where = Where, Ordering = new TaskOrdering(Sort, IsSortDescending).Settled },
        SavedViewPage.TeamCalendar => new SavedViewSettings { CalendarSpan = CalendarSpan == Domain.Views.CalendarSpan.Week ? CalendarSpan : null, CompletionFilter = CompletionFilter, Where = Where },
        SavedViewPage.MyTasks => new SavedViewSettings
        {
            Layout = Layout,
            CalendarSpan = SpanOfLayout,
            CompletionFilter = Layout == ViewLayout.Calendar ? CompletionFilter : null,
            Where = Where,
            Sort = TaskRowOrder.Among(TaskRowOrder.MY_TASKS_SORTS, Sort),
        },
        _ => new SavedViewSettings { Queue = Queue },
    };
}
