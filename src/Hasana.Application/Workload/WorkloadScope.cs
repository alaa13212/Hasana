namespace Hasana.Application.Workload;

/// <summary>The team or portfolio a Workload is opened on, by its id.</summary>
public readonly record struct WorkloadScope(WorkloadScopeKind Kind, long Id)
{
    /// <summary>The Workload of the team with <paramref name="teamId" />.</summary>
    public static WorkloadScope OfTeam(long teamId) => new(WorkloadScopeKind.Team, teamId);

    /// <summary>The Workload of the portfolio with <paramref name="portfolioId" />.</summary>
    public static WorkloadScope OfPortfolio(long portfolioId) => new(WorkloadScopeKind.Portfolio, portfolioId);
}
