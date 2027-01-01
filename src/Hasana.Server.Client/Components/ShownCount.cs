using Hasana.Application.Projects;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>How many tasks a project's view shows, of how many before the filter, and how many its completion filter hides.</summary>
/// <param name="Total">How many would show without the filter; null without one and where that is not known, as <paramref name="Hidden" /> is.</param>
public readonly record struct ShownCount(int Shown, int? Total, int? Hidden)
{
    /// <summary>The count of the project of <paramref name="changes" />, whose tasks a filter narrows when <paramref name="isFiltered" />.</summary>
    public static ShownCount Of(ShownWithChanges<ProjectDetail> changes, bool isFiltered)
    {
        (ProjectDetail shown, ProjectDetail read) = (changes.Shown!, changes.Read!);
        TaskFilter applied = shown.IsCompletedAsked ? TaskFilter.All : shown.Filter;
        (int open, int closed) = CountOf(shown);
        int count = open + closed;
        if (read.Totals is not { } totals)
            return new ShownCount(count, null, applied == TaskFilter.All ? 0 : null);

        (int openBefore, int closedBefore) = CountOf(read);
        int allOpen = totals.Open + open - openBefore;
        int allClosed = totals.All - totals.Open + closed - closedBefore;
        bool isWindowCounted = totals.WindowDays is { } days && read.Since is null && read.WindowDays == days;
        int? inWindow = isWindowCounted ? totals.Completed + closed - closedBefore : isFiltered ? null : closed;
        int? total = applied switch
        {
            TaskFilter.Incomplete => allOpen + closed,
            TaskFilter.OpenAndRecentlyClosed => allOpen + inWindow,
            TaskFilter.CompletedOnly => inWindow,
            _ => allOpen + allClosed,
        };
        int? hidden = applied switch
        {
            TaskFilter.Incomplete => allClosed - closed,
            TaskFilter.OpenAndRecentlyClosed => allClosed - inWindow,
            TaskFilter.CompletedOnly => allOpen + allClosed - inWindow,
            _ => 0,
        };
        return new ShownCount(count, isFiltered && total is { } known ? Math.Max(known, count) : null, hidden is { } some ? Math.Max(some, 0) : null);
    }

    private static (int Open, int Closed) CountOf(ProjectDetail detail)
    {
        ILookup<bool, WorkStatus> byClosed = detail.Sections.SelectMany(section => section.Tasks).Select(task => task.Status).ToLookup(status => status.IsClosed());
        return (byClosed[false].Count(), byClosed[true].Count());
    }
}
