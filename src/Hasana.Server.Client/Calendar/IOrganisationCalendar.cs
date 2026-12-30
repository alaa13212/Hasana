using Hasana.Domain.Calendar;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Calendar;

/// <summary>The organisation's working calendar as the open page shows it, read once for each page.</summary>
public interface IOrganisationCalendar
{
    /// <summary>Runs once the organisation's day has changed since components were last handed the calendar: within about a minute of a midnight that passes on the open page, at once otherwise.</summary>
    event EventHandler? DayChanged;

    /// <summary>The calendar that components take as a cascading parameter; null until it is first read.</summary>
    CascadingValueSource<WorkingCalendar?> Cascade { get; }

    /// <summary>The calendar read for the open page; when the read fails, the one read before it, or null when there is none.</summary>
    Task<WorkingCalendar?> ReadAsync(CancellationToken cancellationToken);
}
