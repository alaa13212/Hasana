using Hasana.Domain.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>
///     What a nested portfolio's row sums up of the projects a reader may read in it and in the portfolios they may read below it, at any depth, each project
///     once: how many last said they are On track, At risk and Off track, and the latest Target finish among them.
/// </summary>
public sealed record PortfolioRollup(int OnTrackCount, int AtRiskCount, int OffTrackCount, DateOnly? LatestFinish)
{
    /// <summary>The rollup of <paramref name="projects" />, each counted once.</summary>
    public static PortfolioRollup Of(IReadOnlyCollection<RolledUpProject> projects) =>
        new(projects.Count(project => project.Status == StatusUpdateValue.OnTrack), projects.Count(project => project.Status == StatusUpdateValue.AtRisk),
            projects.Count(project => project.Status == StatusUpdateValue.OffTrack), projects.Max(project => project.TargetFinish));
}

/// <summary>What a rollup counts of one project: its latest Status update and its Target finish.</summary>
public readonly record struct RolledUpProject(StatusUpdateValue? Status, DateOnly? TargetFinish);
