using Hasana.Application.Projects;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Timelines;

namespace Hasana.Server.Client.Undo;

/// <summary>A change of the dates of the project named <paramref name="Name" /> to <paramref name="Dates" />.</summary>
/// <param name="Edit">What gives the project the new dates.</param>
/// <param name="Back">What gives it the earlier ones again.</param>
public sealed record ProjectDatesChange(string Name, DateRange Dates, ProjectEditBase.ToDates Edit, ProjectEditBase.ToDates Back)
{
    /// <summary>The change of the project of <paramref name="bar" /> to other dates, made today.</summary>
    public static ProjectDatesChange Of(PortfolioBar bar, (DateRange Dates, DateOnly Today) to) =>
        new(bar.Name, to.Dates, bar.Dates.EditTo(to.Dates, (bar.Id, to.Today)), to.Dates.EditTo(bar.Dates, (bar.Id, to.Today)));
}
