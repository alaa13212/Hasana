using Hasana.Domain.Calendar;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Calendar;

/// <summary>The organisation's working calendar as the open page shows it, read once for each page.</summary>
public interface IOrganisationCalendar
{
    /// <summary>The calendar that components take as a cascading parameter; null until it is first read.</summary>
    CascadingValueSource<WorkingCalendar?> Cascade { get; }

    /// <summary>The calendar read for the open page.</summary>
    Task<WorkingCalendar> ReadAsync(CancellationToken cancellationToken);
}
