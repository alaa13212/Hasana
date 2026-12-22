using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Timelines;

/// <summary>The dates of a project, open or not, while one of them, <paramref name="Flag" />, is dragged on its Timeline.</summary>
/// <param name="Held">The dates when the drag began.</param>
/// <param name="Moved">The dates with the one dragged on the day it has come to.</param>
public sealed record MovedDates(TimelineFlag Flag, bool IsOpen, ProjectDates Held, ProjectDates Moved)
{
    /// <summary>The dates of <paramref name="project" /> as a drag of <paramref name="flag" /> takes hold of them.</summary>
    public static MovedDates From(ProjectDetail project, TimelineFlag flag) => new(flag, !project.IsCompleted, project.Dates, project.Dates);

    /// <summary>The dates where <paramref name="drag" /> takes them on <paramref name="scale" />.</summary>
    public MovedDates By(TimelineFlagDrag drag, TimelineScale scale)
    {
        if (DateIn(Held) is not { } held)
            return this;

        DateOnly day = scale.NearestInReach(held.DayNumber + drag.Days);
        return this with { Moved = Flag == TimelineFlag.Start ? Held with { Start = day } : Held with { TargetFinish = day, IsLate = IsOpen && scale.HasPassed(day) } };
    }

    /// <summary>What saves the date dragged on the day it has come to; null when <paramref name="project" /> has it already, or when the drag took it from there.</summary>
    public ProjectDatesForm? ChangeFrom(ProjectDetail project)
    {
        DateOnly? day = DateIn(Moved);
        if (day == DateIn(project.Dates) || day == DateIn(Held))
            return null;

        DateUpdate change = new(day);
        return Flag == TimelineFlag.Start ? new ProjectDatesForm { ProjectId = project.Id, Start = change } : new ProjectDatesForm { ProjectId = project.Id, TargetFinish = change };
    }

    /// <summary>The one of <paramref name="dates" /> that is dragged.</summary>
    private DateOnly? DateIn(ProjectDates dates) => Flag == TimelineFlag.Start ? dates.Start : dates.TargetFinish;
}
