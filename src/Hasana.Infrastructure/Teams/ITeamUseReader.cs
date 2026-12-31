using Hasana.Application.Teams;

namespace Hasana.Infrastructure.Teams;

/// <summary>Finds what elsewhere names a team, and has it name the team no more.</summary>
internal interface ITeamUseReader
{
    /// <summary>The Rules, Task templates and Forms that name the team with <paramref name="teamId" />, those of its own Intake left out.</summary>
    Task<TeamUses> ReadAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Has every Task template and Form that assigns to the team with <paramref name="teamId" />, those of deleted projects included, assign to nobody in its place, once it is among the gone teams. Call it from the decision of a
    ///     change that holds the team. Whoever hands over an Expected deliverable of a Task template that the team was to approve then names somebody, and the template counts as changed by the caller.
    /// </summary>
    Task ForgetAsync(long teamId, CancellationToken cancellationToken);
}
