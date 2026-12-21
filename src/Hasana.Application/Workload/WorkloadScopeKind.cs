namespace Hasana.Application.Workload;

/// <summary>What a Workload is opened on.</summary>
public enum WorkloadScopeKind
{
    /// <summary>A team, with the teams below it.</summary>
    Team,

    /// <summary>A portfolio, with the portfolios nested in it at any depth.</summary>
    Portfolio,
}
