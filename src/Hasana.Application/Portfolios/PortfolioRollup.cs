namespace Hasana.Application.Portfolios;

/// <summary>
///     What a nested portfolio's row sums up of the projects a reader may read in it and in the portfolios they may read below it, at any depth, each project
///     once: how many last said they are On track, At risk and Off track, and the latest Target finish among them.
/// </summary>
public sealed record PortfolioRollup(int OnTrackCount, int AtRiskCount, int OffTrackCount, DateOnly? LatestFinish);
