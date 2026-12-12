using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where every way of assigning a task is checked against <see cref="AssignmentRule" />.</summary>
internal interface IAssignmentGate
{
    /// <summary>Whether the caller may assign people to the tasks of <paramref name="teamId" />.</summary>
    Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The active people the caller may assign to the tasks of <paramref name="teamId" />, ordered by name; none when the caller may not assign.</summary>
    Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Every team with its active people who are not Guests, by name, for someone who may assign the tasks of <paramref name="teamId" />; none otherwise.</summary>
    Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Where <paramref name="form" /> leaves a task of <paramref name="teamId" />: a named person is assigned when the caller may, else their team's Intake gets it.
    ///     Refuses with <see cref="Refusal.AssignmentNotAllowed" />, <see cref="Refusal.GuestCannotBeAssigned" />, <see cref="Refusal.AssigneeNotInTeam" />, <see cref="Refusal.UnknownPerson" /> or <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<AssignmentPlacement> PlaceAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken);
}
