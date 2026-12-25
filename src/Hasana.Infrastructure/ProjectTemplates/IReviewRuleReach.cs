namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Says when review rules may go from one team to another with a project template.</summary>
internal interface IReviewRuleReach
{
    /// <summary>Whether the rules of the team with <paramref name="fromTeamId" /> hold for one of the team with <paramref name="toTeamId" />: it is that team or one below it, or the caller may set its review rules.</summary>
    Task<bool> CanCarryAsync(long fromTeamId, long toTeamId, CancellationToken cancellationToken);
}
