using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.People;

/// <summary>The page of each person, open to everyone in the workspace.</summary>
[RemoteService]
public interface IPersonPageService
{
    /// <summary>
    ///     The person of <paramref name="query" />, deactivated or not, with their teams and the tasks assigned to them that the caller may read: the open ones by when
    ///     they are due and those closed in the last 7 days. Refuses with <see cref="Refusal.UnknownPerson" /> and <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<PersonDetail> GetPageAsync(PersonPageQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     How much open work each member of the team with <paramref name="teamId" /> has, counted from the tasks their pages show the caller; a member with none is left out.
    ///     Refuses with <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<IReadOnlyList<MemberWork>> GetTeamWorkAsync(long teamId, CancellationToken cancellationToken);
}
