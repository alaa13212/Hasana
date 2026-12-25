using Hasana.Application.Reports;

namespace Hasana.Server.Client.Reports;

/// <summary>What one row of a Report's breakdown tells of its tasks and its reviews.</summary>
public readonly record struct BreakdownFigures(CycleFigures Tasks, ReviewFigures Reviews);
