using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page of tasks with a Calendar view, whose month or week, chosen day and picked completion filter its address holds.</summary>
public abstract class CalendarPageBase : NamedViewPageBase
{
    /// <summary>The completion filters a view that shows tasks by their dates offers.</summary>
    protected static readonly IReadOnlyList<TaskFilter> UNWINDOWED_FILTERS = [TaskFilter.All, TaskFilter.Incomplete];

    /// <summary>What the address has the Calendar view show at a time: <see cref="ProjectLink.WEEK_SPAN" />, anything else for a month.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ProjectLink.SPAN_QUERY)]
    public string? CalendarSpanText { get; set; }

    /// <summary>The day of the month or week the address has the Calendar view show, as an ISO date; anything else for today.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ProjectLink.DAY_QUERY)]
    public string? CalendarDayText { get; set; }

    /// <summary>The completion filter the address has the page show its tasks by; anything unknown for the one it starts with.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ProjectLink.SHOW_QUERY)]
    public string? ShowText { get; set; }

    /// <summary>What the Calendar view shows at a time, which the page keeps while it shows another layout.</summary>
    protected CalendarSpan CalendarSpan { get; private set; }

    /// <summary>The day the Calendar view stands on; null for today.</summary>
    protected DateOnly? CalendarDay { get; private set; }

    /// <summary>The completion filter picked in place of <see cref="OwnCompletionFilter" />; null for none.</summary>
    protected TaskFilter? PickedCompletionFilter { get; private set; }

    /// <summary>The completion filter the layout shown starts with; null while that is not known.</summary>
    protected abstract TaskFilter? OwnCompletionFilter { get; }

    /// <summary>The query parameters that hold what the page now shows of its tasks, by their completion and in any other way it offers.</summary>
    protected virtual Dictionary<string, object?> ShownQuery => new() { [ProjectLink.SHOW_QUERY] = LayoutAddress.WriteShow(PickedCompletionFilter) };

    /// <summary>Whether the Calendar view's list of a day is open.</summary>
    protected bool IsDayListed { get; set; }

    protected override bool IsSomethingOpen => IsDayListed;

    /// <summary>Whether the page shows its Calendar view.</summary>
    protected abstract bool IsCalendar { get; }

    /// <summary>Whether the screen is a phone's.</summary>
    protected bool IsPhone { get; private set; }

    [Inject]
    protected IOrganisationCalendar OrganisationCalendar { get; set; } = null!;

    [Inject]
    private IBrowserDocument PhoneDocument { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        DisposeWithComponent(await PhoneDocument.WatchPhoneAsync(FitAsync));
        await base.OnInitializedAsync();
    }

    protected override void ShowAfresh()
    {
        base.ShowAfresh();
        CalendarSpan = CalendarSpan.Month;
        CalendarDay = null;
        PickedCompletionFilter = null;
        IsDayListed = false;
    }

    protected override void TakeUpAddress()
    {
        base.TakeUpAddress();
        if (!IsCalendar)
        {
            IsDayListed = false;
            return;
        }

        CalendarSpan = LayoutAddress.ReadSpan(CalendarSpanText);
        CalendarDay = CalendarDayText.TryParseIsoDate(out DateOnly day) ? day : null;
        PickCompletionFilterOfAddress();
    }

    /// <summary>Picks the completion filter the address holds, or none.</summary>
    protected void PickCompletionFilterOfAddress() => PickedCompletionFilter = LayoutAddress.ReadShow(ShowText);

    protected override void Show(SavedViewSettings settings)
    {
        CalendarSpan = settings.CalendarSpan ?? CalendarSpan.Month;
        CalendarDay = null;
        PickedCompletionFilter = settings.CompletionFilter;
        base.Show(settings);
    }

    protected override Dictionary<string, object?> QueryOf(SavedViewSettings settings) => new(base.QueryOf(settings))
    {
        [ProjectLink.SPAN_QUERY] = LayoutAddress.WriteSpan(settings.CalendarSpan),
        [ProjectLink.DAY_QUERY] = null,
        [ProjectLink.SHOW_QUERY] = LayoutAddress.WriteShow(settings.CompletionFilter),
    };

    /// <summary>Has the address hold the day a Calendar view opened on.</summary>
    protected override async Task OnLoadedAsync()
    {
        if (!IsCalendar || CalendarDay is not null || IsAddressBehind)
            return;

        if (await OrganisationCalendar.ReadAsync(CancellationToken.None) is { } calendar && IsCalendar)
            NavigateAfterRender(Navigation.GetUriWithQueryParameter(ProjectLink.DAY_QUERY, calendar.Today.ToIsoDate()));
    }

    private Task FitAsync(bool isPhone) => InvokeAsync(() =>
    {
        IsPhone = isPhone;
        StateHasChanged();
    });

    /// <summary><paramref name="filter" /> as a view that shows tasks by their dates takes it: one with a completion window becomes All.</summary>
    internal static TaskFilter? WithoutWindow(TaskFilter? filter) => filter is null or TaskFilter.Incomplete ? filter : TaskFilter.All;

    /// <summary>Shows the tasks <paramref name="filter" /> lets through and names it in the address.</summary>
    protected virtual Task PickCompletionFilterAsync(TaskFilter filter)
    {
        PickedCompletionFilter = filter == OwnCompletionFilter ? null : filter;
        return MoveToAsync(Spelled(Navigation.GetUriWithQueryParameters(ShownQuery)));
    }

    /// <summary>Shows another month or week, or another day of the one shown, and names it in the address.</summary>
    protected void MoveCalendar(CalendarPlace place) => Navigation.Replace(Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>
    {
        [ProjectLink.SPAN_QUERY] = LayoutAddress.WriteSpan(place.Span),
        [ProjectLink.DAY_QUERY] = place.Day.ToIsoDate(),
    }));
}
