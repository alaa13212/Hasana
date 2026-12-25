using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Extensions;
using Hasana.Domain.Views;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.CalendarViews;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page of tasks with a Calendar view, whose month or week and chosen day its address holds.</summary>
public abstract class CalendarPageBase : NamedViewPageBase
{
    /// <summary>What the address has the Calendar view show at a time: <see cref="ProjectLink.WEEK_SPAN" />, anything else for a month.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ProjectLink.SPAN_QUERY)]
    public string? CalendarSpanText { get; set; }

    /// <summary>The day of the month or week the address has the Calendar view show, as an ISO date; anything else for today.</summary>
    [Parameter, SupplyParameterFromQuery(Name = ProjectLink.DAY_QUERY)]
    public string? CalendarDayText { get; set; }

    /// <summary>What the Calendar view shows at a time, which the page keeps while it shows another layout.</summary>
    protected CalendarSpan CalendarSpan { get; private set; }

    /// <summary>The day the Calendar view stands on; null for today.</summary>
    protected DateOnly? CalendarDay { get; private set; }

    /// <summary>Whether the Calendar view's list of a day is open.</summary>
    protected bool IsDayListed { get; set; }

    /// <summary>Whether the page shows its Calendar view.</summary>
    protected abstract bool IsCalendar { get; }

    [Inject]
    protected IOrganisationCalendar OrganisationCalendar { get; set; } = null!;

    protected override void ShowAfresh()
    {
        base.ShowAfresh();
        CalendarSpan = CalendarSpan.Month;
        CalendarDay = null;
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
    }

    protected override void Show(SavedViewSettings settings)
    {
        CalendarSpan = settings.CalendarSpan ?? CalendarSpan.Month;
        CalendarDay = null;
        base.Show(settings);
    }

    protected override Dictionary<string, object?> QueryOf(SavedViewSettings settings) => new(base.QueryOf(settings))
    {
        [ProjectLink.SPAN_QUERY] = LayoutAddress.WriteSpan(settings.CalendarSpan),
        [ProjectLink.DAY_QUERY] = null,
    };

    /// <summary>Has the address hold the day a Calendar view opened on.</summary>
    protected override async Task OnLoadedAsync()
    {
        if (!IsCalendar || CalendarDay is not null || IsAddressBehind)
            return;

        if (await OrganisationCalendar.ReadAsync(CancellationToken.None) is { } calendar && IsCalendar)
            NavigateAfterRender(Navigation.GetUriWithQueryParameter(ProjectLink.DAY_QUERY, calendar.Today.ToIsoDate()));
    }

    /// <summary>Shows another month or week, or another day of the one shown, and names it in the address.</summary>
    protected void MoveCalendar(CalendarPlace place) => Navigation.NavigateTo(Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>
    {
        [ProjectLink.SPAN_QUERY] = LayoutAddress.WriteSpan(place.Span),
        [ProjectLink.DAY_QUERY] = place.Day.ToIsoDate(),
    }), replace: true);
}
