using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Timelines;

/// <summary>A project's dates while one of them, <paramref name="Flag" />, is dragged on its Timeline.</summary>
/// <param name="Held">The dates when the drag began.</param>
/// <param name="Moved">The dates with the one dragged on the day it has come to.</param>
public sealed record MovedDates(TimelineFlag Flag, ProjectDates Held, ProjectDates Moved)
{
    /// <summary>The dates where <paramref name="drag" /> takes them on <paramref name="scale" />.</summary>
    public MovedDates By(TimelineFlagDrag drag, TimelineScale scale)
    {
        return this with { Moved = Flag == TimelineFlag.Start ? Held with { Start = MovedFrom(Held.Start) } : Held with { TargetFinish = MovedFrom(Held.TargetFinish) } };

        DateOnly? MovedFrom(DateOnly? date) => date is { } day ? scale.NearestInReach(day.DayNumber + drag.Days) : null;
    }

    /// <summary>What saves the date dragged on the day it has come to; null when <paramref name="project" /> has it already.</summary>
    public ProjectDatesForm? ChangeFrom(ProjectDetail project) => Flag switch
    {
        TimelineFlag.Start when Moved.Start != project.Dates.Start => new ProjectDatesForm { ProjectId = project.Id, Start = new DateUpdate(Moved.Start) },
        TimelineFlag.TargetFinish when Moved.TargetFinish != project.Dates.TargetFinish => new ProjectDatesForm { ProjectId = project.Id, TargetFinish = new DateUpdate(Moved.TargetFinish) },
        _ => null,
    };
}
