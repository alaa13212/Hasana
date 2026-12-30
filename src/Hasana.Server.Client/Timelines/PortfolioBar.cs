using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Timelines;

/// <summary>A line of a portfolio's timeline: a dated project from its start date to its Target finish with its dated Milestones, or a nested portfolio from its earliest start to its latest Target finish.</summary>
/// <param name="Id">The id of the project or nested portfolio.</param>
/// <param name="Href">The page the line opens.</param>
public sealed record PortfolioBar(long Id, string Name, string Href, DateRange Dates)
{
    /// <summary>How many pixels of the chart stay free between the last Milestone and the name.</summary>
    private const int ROOM_BEFORE_NAME = 4;

    /// <summary>The project's row in the portfolio; null for a nested portfolio.</summary>
    public PortfolioProjectRow? Project { get; private init; }

    /// <summary>The project's dated Milestones; none for a nested portfolio.</summary>
    public IReadOnlyList<MilestoneView> Milestones { get; private init; } = [];

    /// <summary>What tells the line from the others.</summary>
    public string Key => Project is { } project ? KeyOf(project) : PortfolioKeyOf(Id);

    /// <summary>Whether the reader may drag the bar and its edges, which changes the project's dates.</summary>
    public bool CanMove => Project is { CanEdit: true, IsCompletedDelivery: false };

    /// <summary>The first day covered: the start, or the finish where there is none.</summary>
    public DateOnly First => Dates.Start is { } start && !(Dates.End < start) ? start : Last;

    /// <summary>The last day covered: the finish, or the start where there is none.</summary>
    public DateOnly Last => (Dates.End ?? Dates.Start)!.Value;

    /// <summary>The days the chart has to show for the line.</summary>
    public IEnumerable<DateOnly> Days => [First, Last, .. Milestones.Select(milestone => milestone.Date!.Value)];

    /// <summary>How much of the project's tasks is completed, from 0 to 100; 0 for a nested portfolio.</summary>
    public int DonePercent => Project?.Headline is { TaskCount: > 0 } headline ? headline.CompletedTaskCount * 100 / headline.TaskCount : 0;

    /// <summary>The classes that draw a nested portfolio, a late project or a completed one.</summary>
    public string Class => Project is not { } project ? "is-portfolio" : project.Headline.IsLate ? "is-late" : project.Headline.IsCompleted ? "is-completed" : string.Empty;

    /// <summary>The <see cref="Key" /> of the line of a nested portfolio.</summary>
    public static string KeyOf(NestedPortfolioRow row) => PortfolioKeyOf(row.PortfolioId);

    /// <summary>The <see cref="Key" /> of the line of a project.</summary>
    public static string KeyOf(PortfolioProjectRow row) => $"project-{row.ProjectId.ToInvariantString()}";

    /// <summary>The dated lines of <paramref name="detail" /> as <paramref name="shown" /> asks.</summary>
    public static IReadOnlyList<PortfolioBar> ListOf(PortfolioDetail detail, PortfolioBarsShown shown)
    {
        ILookup<long, MilestoneView> dated = shown.Milestones.Where(listed => listed.Milestone.Date is not null).ToLookup(listed => listed.ProjectId, listed => listed.Milestone);
        IEnumerable<PortfolioBar> portfolios = shown.Shape.PortfoliosOf(detail)
            .Select(row => new PortfolioBar(row.PortfolioId, row.Name, PortfolioLink.PathWithTrailOf(row.PortfolioId, [detail.Id]), new DateRange(row.Rollup.EarliestStart, row.Rollup.LatestFinish)));
        IEnumerable<PortfolioBar> projects = shown.Shape.ProjectsOf(detail)
            .Select(row => new PortfolioBar(row.ProjectId, row.Name, ProjectLink.OverviewPathOf(row.ProjectId), new DateRange(row.Facts.StartDate, row.Headline.TargetFinish)) { Project = row, Milestones = dated[row.ProjectId].ToList() });
        return portfolios.Concat(projects).Where(bar => bar.Dates is not { Start: null, End: null }).ToList();
    }

    /// <summary>The edges of the bar on <paramref name="scale" />.</summary>
    public TimelineEdges EdgesOn(TimelineScale scale) => new(scale.StartOf(First), scale.EndOf(Last));

    /// <summary>How far past the bar's end the name starts on <paramref name="scale" />, clear of the Milestones that stand there.</summary>
    public int RoomBeforeNameOn(TimelineScale scale)
    {
        int end = EdgesOn(scale).Right;
        return Milestones.Select(milestone => scale.MiddleOf(milestone.Date!.Value) + TimelineTask.DIAMOND_WIDTH / 2 + ROOM_BEFORE_NAME - end).Append(0).Max();
    }

    /// <summary>Whether the bar can be dragged on <paramref name="scale" />: the reader may move it and all of it is on the chart.</summary>
    public bool CanMoveOn(TimelineScale scale) => CanMove && scale.IsInReach(First) && scale.IsInReach(Last);

    /// <summary>The bar where <paramref name="drag" /> takes it on <paramref name="scale" />: on the chart, with neither edge past the other.</summary>
    public PortfolioBar MovedBy(TimelineDrag drag, TimelineScale scale)
    {
        int earliest = Math.Min(0, scale.FirstInReach.DayNumber - First.DayNumber);
        int latest = Math.Max(0, scale.LastInReach.DayNumber - Last.DayNumber);
        int length = Last.DayNumber - First.DayNumber;
        return drag.Grip switch
        {
            TimelineGrip.Start => this with { Dates = Dates with { Start = First.AddDays(Math.Clamp(drag.Days, earliest, length)) } },
            TimelineGrip.Due => this with { Dates = Dates with { End = Last.AddDays(Math.Clamp(drag.Days, -length, latest)) } },
            _ => MovedWhole(Math.Clamp(drag.Days, earliest, latest)),
        };
    }

    private static string PortfolioKeyOf(long portfolioId) => $"portfolio-{portfolioId.ToInvariantString()}";

    private PortfolioBar MovedWhole(int days) => this with { Dates = new DateRange(Dates.Start?.AddDays(days), Dates.End?.AddDays(days)) };
}

/// <summary>What the timeline of a portfolio shows: the items its table lists by <c>Shape</c>, with the <c>Milestones</c> of its projects.</summary>
public readonly record struct PortfolioBarsShown(PortfolioTableShape Shape, IReadOnlyList<PortfolioMilestone> Milestones);
