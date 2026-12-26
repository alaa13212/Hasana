using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class SectionProgressReader(HasanaDbContext db, IWorkingCalendarService calendar, TimeProvider clock) : ISectionProgressReader
{
    public async Task<IReadOnlyList<SectionProgress>> ReadAsync(Project project, CancellationToken cancellationToken)
    {
        List<SectionHeading> sections = await db.Sections.AsNoTracking()
            .Where(section => section.ProjectId == project.Id)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .Select(section => new SectionHeading(section.Id, section.Name))
            .ToListAsync(cancellationToken);
        return sections.Count == 0 ? [] : await ReadOnAsync(new SectionProgressRequest(project, sections, (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today), cancellationToken);
    }

    public async Task<IReadOnlyList<SectionProgress>> ReadOnAsync(SectionProgressRequest request, CancellationToken cancellationToken)
    {
        (Project project, IReadOnlyList<SectionHeading> sections, DateOnly today) = request;
        if (sections.Count == 0)
            return [];

        int? windowDays = project.Kind == ProjectKind.Backlog ? await db.ReadBacklogWindowDaysAsync(cancellationToken) : null;
        DateTimeOffset? since = windowDays is { } days ? clock.GetUtcNow().DaysBefore(days) : null;
        List<SectionTally> tallies = await db.TaskHomes.AsNoTracking()
            .Where(home => home.ProjectId == project.Id && home.SectionId != null)
            .SelectTested(db.IsLateOn(today).Of((TaskHome home) => home.Task), PartOf(since))
            .GroupBy(part => new { part.SectionId, part.Part })
            .Select(group => new SectionTally(group.Key.SectionId, group.Key.Part, group.Count()))
            .ToListAsync(cancellationToken);
        return SectionProgress.ListOf(sections, new SectionTallies(tallies, windowDays));
    }

    /// <summary>The part a task is in, given whether it is late, in a project whose completed work counts from <paramref name="since" />, or all of it when null.</summary>
    private static Expression<Func<TaskHome, bool, SectionedPart>> PartOf(DateTimeOffset? since)
    {
        IReadOnlyList<WorkStatus> inReview = OverviewCounts.ReviewStatuses;
        return (home, isLate) => new SectionedPart
        {
            SectionId = home.SectionId!.Value,
            Part = home.Task.ClosedAt != null ? (since == null || home.Task.ClosedAt >= since ? SectionPart.Completed : null)
                : isLate ? SectionPart.Late
                : home.Task.Status == WorkStatus.AwaitingDecision ? SectionPart.AwaitingDecision
                : inReview.Contains(home.Task.Status) ? SectionPart.InReview
                : SectionPart.OtherOpen,
        };
    }

    private sealed class SectionedPart
    {
        public long SectionId { get; init; }

        public SectionPart? Part { get; init; }
    }
}
