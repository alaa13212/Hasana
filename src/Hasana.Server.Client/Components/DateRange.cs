using Hasana.Application.Projects;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>The days something runs, such as a task or a project: an optional Start date and the date it ends on.</summary>
/// <param name="Start">The first day; null for a single date.</param>
/// <param name="End">The last day, or the single date; null for none.</param>
public readonly record struct DateRange(DateOnly? Start, DateOnly? End)
{
    /// <summary>The change of a project's dates from these to <paramref name="dates" />, which leaves alone the one that stays.</summary>
    public ProjectEditBase.ToDates EditTo(DateRange dates, (long ProjectId, DateOnly Today) at) =>
        new(at.ProjectId, Start == dates.Start ? null : new DateUpdate(dates.Start), End == dates.End ? null : new DateUpdate(dates.End), at.Today);
}
