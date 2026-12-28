namespace Hasana.Infrastructure.Goals;

/// <summary>Clears the Goal owners that a change of teams, roles or accounts takes out of the people who may own the goal.</summary>
internal interface IDepartedGoalOwners
{
    /// <summary>
    ///     Within the open change that alters the teams, roles or account of the people with <paramref name="personIds" /> or moves the teams with <paramref name="movedTeamIds" />, before
    ///     it is saved, clears the owner of every goal they may no longer own once it is, and records it as done by Hasana. Answers whether it cleared any.
    /// </summary>
    Task<bool> ClearAsync(IReadOnlyList<long> personIds, IReadOnlyList<long> movedTeamIds, CancellationToken cancellationToken);
}
