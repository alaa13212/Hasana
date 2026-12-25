namespace Hasana.Infrastructure.Teams;

/// <summary>Keeps the policy change list of each team.</summary>
internal interface ITeamPolicyLog
{
    /// <summary>Adds <paramref name="edit" />, made by the caller now, to be saved with the change.</summary>
    Task RecordAsync(PolicyEdit edit, CancellationToken cancellationToken);
}
