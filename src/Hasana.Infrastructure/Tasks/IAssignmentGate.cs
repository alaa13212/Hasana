using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where every way of assigning a person to a team's task is checked against <see cref="AssignmentRule" />.</summary>
internal interface IAssignmentGate
{
    /// <summary>Whether the caller may assign people to the tasks of <paramref name="teamId" />.</summary>
    Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The active people the caller may assign to the tasks of <paramref name="teamId" />, ordered by name; none when the caller may not assign.</summary>
    Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses unless the caller may assign <paramref name="assigneeId" /> to the tasks of <paramref name="teamId" />:
    ///     <see cref="Refusal.AssignmentNotAllowed" />, <see cref="Refusal.GuestCannotBeAssigned" />,
    ///     <see cref="Refusal.AssigneeNotInTeam" /> or <see cref="Refusal.UnknownPerson" />.
    /// </summary>
    Task RequireAsync(long teamId, long assigneeId, CancellationToken cancellationToken);
}
