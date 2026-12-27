using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A Delivery project's start date and Target finish, with the first Target finish and whether the project is late.</summary>
/// <param name="FirstTargetFinish">The first Target finish ever set, kept when the Target finish moves or is cleared; null while none was set.</param>
/// <param name="IsLate">Whether the project is open and its Target finish has passed.</param>
public sealed record ProjectDates(DateOnly? Start, DateOnly? TargetFinish, DateOnly? FirstTargetFinish, bool IsLate)
{
    /// <summary>No dates, as a Backlog has.</summary>
    public static ProjectDates None { get; } = new(null, null, null, IsLate: false);

    /// <summary>Whether the Target finish is set and is no longer the first one.</summary>
    public bool IsMoved => TargetFinish is { } targetFinish && FirstTargetFinish is { } first && targetFinish != first;

    /// <summary>The dates of <paramref name="project" /> as they stand on <paramref name="today" />.</summary>
    public static ProjectDates From(Project project, DateOnly today) =>
        new(project.StartDate, project.TargetFinish, project.FirstTargetFinish, project.IsLateOn(today));

    /// <summary>The dates of an open project, or of one that is not when <paramref name="isCompleted" />, once <paramref name="edit" /> is made.</summary>
    public ProjectDates With(ProjectEditBase.ToDates edit, bool isCompleted)
    {
        DateOnly? targetFinish = edit.TargetFinishFrom(TargetFinish);
        return new ProjectDates(edit.StartFrom(Start), targetFinish, FirstTargetFinish ?? targetFinish, !isCompleted && targetFinish < edit.Today);
    }
}
