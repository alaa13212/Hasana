using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Calendar;

internal sealed class OrganisationCalendar : IOrganisationCalendar, IDisposable
{
    private readonly IWorkingCalendarService _calendars;
    private readonly TimeProvider _clock;
    private readonly NavigationManager _navigation;
    private readonly ILogger<OrganisationCalendar> _logger;
    private WorkingCalendar? _current;
    private Task<WorkingCalendar>? _read;
    private string? _readFor;

    public CascadingValueSource<WorkingCalendar?> Cascade { get; }

    public OrganisationCalendar(IWorkingCalendarService calendars, TimeProvider clock, NavigationManager navigation, ILogger<OrganisationCalendar> logger)
    {
        _calendars = calendars;
        _clock = clock;
        _navigation = navigation;
        _logger = logger;
        Cascade = new CascadingValueSource<WorkingCalendar?>(ReadForFirstComponent, isFixed: false);
        _navigation.LocationChanged += ReadForPageOpened;
    }

    public Task<WorkingCalendar> ReadAsync(CancellationToken cancellationToken)
    {
        string page = _navigation.PagePath();
        if (_read is null or { IsFaulted: true } or { IsCanceled: true } || _readFor != page)
        {
            _readFor = page;
            _read = FetchAsync();
            _ = ShowAsync(_read);
        }

        return _read.WaitAsync(cancellationToken);
    }

    public void Dispose() => _navigation.LocationChanged -= ReadForPageOpened;

    private async Task<WorkingCalendar> FetchAsync() => new(await _calendars.GetCalendarSettingsAsync(CancellationToken.None), _clock);

    /// <summary>Hands what <paramref name="read" /> brings to every component, unless a later page is open; they keep the calendar they have when it fails.</summary>
    private async Task ShowAsync(Task<WorkingCalendar> read)
    {
        WorkingCalendar calendar;
        try
        {
            calendar = await read;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Organisation calendar: reading the settings for page {Page} failed.", _readFor);
            return;
        }

        if (_read != read)
            return;

        _current = calendar;
        await Cascade.NotifyChangedAsync(calendar);
    }

    /// <summary>Starts the read as the first component takes the calendar, and gives it what is known by then.</summary>
    private WorkingCalendar? ReadForFirstComponent()
    {
        _ = ReadAsync(CancellationToken.None);
        return _current;
    }

    /// <summary>Reads the settings again as another page opens, once any page has read them.</summary>
    private void ReadForPageOpened(object? sender, LocationChangedEventArgs args)
    {
        if (_read is not null)
            _ = ReadAsync(CancellationToken.None);
    }
}
