using Hasana.Application.Calendar;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Calendar;

internal sealed class OrganisationCalendar : IOrganisationCalendar, IAsyncDisposable
{
    public event EventHandler? DayChanged;

    private readonly IWorkingCalendarService _calendars;
    private readonly TimeProvider _clock;
    private readonly NavigationManager _navigation;
    private readonly IBrowserDocument _document;
    private readonly ILogger<OrganisationCalendar> _logger;
    private CalendarSettings? _settings;
    private WorkingCalendar? _current;

    /// <summary>The organisation's day as components were last handed the calendar.</summary>
    private DateOnly _day;

    /// <summary>Runs as the organisation's next day begins; null until the settings are read.</summary>
    private ITimer? _midnight;

    /// <summary>The watch for the page showing again; null until the settings are read.</summary>
    private Task<IAsyncDisposable>? _shownWatch;

    private bool _isDisposed;
    private Task<WorkingCalendar?>? _read;
    private long _lastRead;

    /// <summary>The page the last read was for; null before the first and after one that failed.</summary>
    private string? _readFor;

    public CascadingValueSource<WorkingCalendar?> Cascade { get; }

    public OrganisationCalendar(IWorkingCalendarService calendars, TimeProvider clock, NavigationManager navigation, IBrowserDocument document, ILogger<OrganisationCalendar> logger)
    {
        _calendars = calendars;
        _clock = clock;
        _navigation = navigation;
        _document = document;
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

    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        _navigation.LocationChanged -= ReadForPageOpened;
        if (_midnight is not null)
            await _midnight.DisposeAsync();

        if (_shownWatch is not null)
            _ = StopAsync(_shownWatch);
    }

    /// <summary>Ends a watch as soon as it has begun, which may be never.</summary>
    private static async Task StopAsync(Task<IAsyncDisposable> watch) => await (await watch).DisposeAsync();

    /// <summary>Reads the settings for <paramref name="page" /> and hands the calendar to every component, unless a later read has started; a read that fails leaves them the one they have.</summary>
    private async Task<WorkingCalendar?> FetchAsync(string page)
    {
        long read = ++_lastRead;
        CalendarSettings settings;
        try
        {
            RecentReading recent = new(_clock.GetTimestamp()) { CanShowOlder = true };
            settings = await recent.RunAsync(() => _calendars.GetCalendarSettingsAsync(CancellationToken.None), newer => TakeIfLast(newer, read));
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Organisation calendar: reading the settings for page {Page} failed.", page);
            if (read == _lastRead)
                _readFor = null;

            return _current;
        }

        TakeIfLast(settings, read);
        return new WorkingCalendar(settings, _clock);
    }

    /// <summary>Hands the calendar of <paramref name="settings" /> to every component, unless a later read than <paramref name="read" /> has started.</summary>
    private void TakeIfLast(CalendarSettings settings, long read)
    {
        if (read != _lastRead || _isDisposed)
            return;

        _settings = settings;
        HandOut(settings);
        _shownWatch ??= _document.WatchShownAsync(FollowDayAsync);
    }

    /// <summary>Hands every component a new calendar of <paramref name="settings" />, tells when its day is another one than before, and awaits the next.</summary>
    private void HandOut(CalendarSettings settings)
    {
        WorkingCalendar calendar = new(settings, _clock);
        DateOnly today = calendar.Today;
        bool isNewDay = _current is not null && today != _day;
        _current = calendar;
        _day = today;
        _ = Cascade.NotifyChangedAsync(calendar);
        AwaitMidnight(calendar);
        if (isNewDay)
            DayChanged?.Invoke(this, EventArgs.Empty);
    }

    private void AwaitMidnight(WorkingCalendar calendar)
    {
        TimeSpan wait = calendar.StartOf(_day.AddDays(1)) - calendar.Now;
        if (wait < TimeSpan.Zero)
            wait = TimeSpan.Zero;

        if (_midnight is null)
            _midnight = _clock.CreateTimer(_ => FollowDayAsync(), null, wait, Timeout.InfiniteTimeSpan);
        else
            _midnight.Change(wait, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Hands out the calendar anew when the organisation's day has changed since it last was, and awaits its midnight otherwise.</summary>
    private Task FollowDayAsync()
    {
        if (_isDisposed || _settings is not { } settings || _current is not { } calendar)
            return Task.CompletedTask;

        if (calendar.Today == _day)
            AwaitMidnight(calendar);
        else
            HandOut(settings);

        return Task.CompletedTask;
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
