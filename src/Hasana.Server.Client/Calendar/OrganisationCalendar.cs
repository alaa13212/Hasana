using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Reading;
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
    private Task<WorkingCalendar?>? _read;
    private long _lastRead;

    /// <summary>The page the last read was for; null before the first and after one that failed.</summary>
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

    public Task<WorkingCalendar?> ReadAsync(CancellationToken cancellationToken)
    {
        string page = _navigation.PagePath();
        if (_read is null || _readFor != page)
        {
            _readFor = page;
            _read = FetchAsync(page);
        }

        return _read.WaitAsync(cancellationToken);
    }

    public void Dispose() => _navigation.LocationChanged -= ReadForPageOpened;

    /// <summary>Reads the settings for <paramref name="page" /> and hands the calendar to every component, unless a later read has started; a read that fails leaves them the one they have.</summary>
    private async Task<WorkingCalendar?> FetchAsync(string page)
    {
        long read = ++_lastRead;
        WorkingCalendar calendar;
        try
        {
            RecentReading recent = new(_clock.GetTimestamp()) { CanShowOlder = true };
            calendar = new WorkingCalendar(await recent.RunAsync(() => _calendars.GetCalendarSettingsAsync(CancellationToken.None), newer => TakeIfLast(new WorkingCalendar(newer, _clock), read)), _clock);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Organisation calendar: reading the settings for page {Page} failed.", page);
            if (read == _lastRead)
                _readFor = null;

            return _current;
        }

        TakeIfLast(calendar, read);
        return calendar;
    }

    /// <summary>Hands <paramref name="calendar" /> to every component, unless a later read than <paramref name="read" /> has started.</summary>
    private void TakeIfLast(WorkingCalendar calendar, long read)
    {
        if (read != _lastRead)
            return;

        _current = calendar;
        _ = Cascade.NotifyChangedAsync(calendar);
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
