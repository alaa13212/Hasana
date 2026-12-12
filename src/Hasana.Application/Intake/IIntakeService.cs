using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Intake;

[RemoteService]
public interface IIntakeService
{
    /// <summary>
    ///     The open tasks waiting with no person in a team's Intake and in that of every team below it, the team itself
    ///     first, oldest task first, leaving out tasks the caller may not read; refuses with <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(long teamId, CancellationToken cancellationToken);
}
