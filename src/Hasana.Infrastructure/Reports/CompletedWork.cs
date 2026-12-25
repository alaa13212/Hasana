using Hasana.Domain.Reports;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reports;

/// <summary>The tasks among <paramref name="Tasks" /> that were last completed from <paramref name="From" /> until just before <paramref name="Until" />.</summary>
internal readonly record struct CompletedWork(IQueryable<TaskItem> Tasks, DateTimeOffset From, DateTimeOffset Until)
{
    /// <summary>The id of the person who had each task when it was completed, those others had left out; null for whoever had it.</summary>
    public long? AssigneeId { get; init; }

    /// <summary>The ids of the teams whose part of each task is measured, those they were never with left out; null to measure the whole.</summary>
    public IReadOnlyCollection<long>? TeamIds { get; init; }

    /// <summary>Whether the part of each team is measured too.</summary>
    public bool IsByTeam { get; init; }

    /// <summary>Whether <paramref name="course" /> is that of a task the work holds.</summary>
    public bool Holds(TaskCourse course) => (AssigneeId is null || course.AssigneeId == AssigneeId) && (TeamIds is null || course.WasWithAny(TeamIds));
}
