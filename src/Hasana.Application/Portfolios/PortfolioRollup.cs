using Hasana.Application.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>
///     What is summed up of the projects a reader may read in a portfolio and in the portfolios they may read below it, at any depth, each project once: how many
///     last said they are On track, At risk and Off track, and the latest Target finish among them.
/// </summary>
public sealed record PortfolioRollup(int OnTrackCount, int AtRiskCount, int OffTrackCount, DateOnly? LatestFinish)
{
    /// <summary>The rollup of a portfolio with no projects the reader may read.</summary>
    public static PortfolioRollup None { get; } = new(0, 0, 0, null);

    /// <summary>How many projects there are.</summary>
    public int ProjectCount { get; init; }

    /// <summary>How many projects last said they are On hold.</summary>
    public int OnHoldCount { get; init; }

    /// <summary>How many projects last said they are Complete or Dropped.</summary>
    public int EndedCount { get; init; }

    /// <summary>How many open Delivery projects are past their Target finish.</summary>
    public int LateCount { get; init; }

    /// <summary>The earliest start date among the projects; null when none has one.</summary>
    public DateOnly? EarliestStart { get; init; }

    /// <summary>How many Delivery projects have said nothing of how they are going.</summary>
    public int UnsaidCount { get; init; }

    /// <summary>The rollup <paramref name="counts" /> was counted for.</summary>
    public static PortfolioRollup From(PortfolioRollupCounts counts) => new(counts.OnTrackCount, counts.AtRiskCount, counts.OffTrackCount, counts.LatestFinish)
    {
        ProjectCount = counts.ProjectCount,
        UnsaidCount = counts.UnsaidCount,
        OnHoldCount = counts.OnHoldCount,
        EndedCount = counts.EndedCount,
        LateCount = counts.LateCount,
        EarliestStart = counts.EarliestStart,
    };

    /// <summary>How many projects are counted by <paramref name="standing" />.</summary>
    public int CountOf(PortfolioStanding standing) => standing switch
    {
        PortfolioStanding.OnTrack => OnTrackCount,
        PortfolioStanding.AtRisk => AtRiskCount,
        PortfolioStanding.OffTrack => OffTrackCount,
        PortfolioStanding.OnHold => OnHoldCount,
        PortfolioStanding.Ended => EndedCount,
        PortfolioStanding.Unsaid => UnsaidCount,
        PortfolioStanding.Late => LateCount,
        _ => throw new ArgumentOutOfRangeException(nameof(standing)),
    };

    /// <summary>The rollup once the headline of one of its projects goes from <paramref name="from" /> to <paramref name="to" />.</summary>
    public PortfolioRollup WithChange(ProjectHeadline from, ProjectHeadline to) => Counting(from, -1).Counting(to, 1);

    private PortfolioRollup Counting(ProjectHeadline headline, int change)
    {
        int Of(PortfolioStanding standing) => CountOf(standing) + (headline.IsCountedAs(standing) ? change : 0);
        return this with
        {
            OnTrackCount = Of(PortfolioStanding.OnTrack),
            AtRiskCount = Of(PortfolioStanding.AtRisk),
            OffTrackCount = Of(PortfolioStanding.OffTrack),
            OnHoldCount = Of(PortfolioStanding.OnHold),
            EndedCount = Of(PortfolioStanding.Ended),
            UnsaidCount = Of(PortfolioStanding.Unsaid),
            LateCount = Of(PortfolioStanding.Late),
        };
    }
}

/// <summary>What is counted of the projects under the portfolio with <c>PortfolioId</c> for its rollup.</summary>
public sealed class PortfolioRollupCounts
{
    public long PortfolioId { get; init; }

    public int ProjectCount { get; init; }

    public int OnTrackCount { get; init; }

    public int AtRiskCount { get; init; }

    public int OffTrackCount { get; init; }

    public int OnHoldCount { get; init; }

    public int UnsaidCount { get; init; }

    public int EndedCount { get; init; }

    public int LateCount { get; init; }

    public DateOnly? EarliestStart { get; init; }

    public DateOnly? LatestFinish { get; init; }
}
