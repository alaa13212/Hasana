using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Teams;

/// <summary>The one gate every way of assigning a person to a team's task goes through.</summary>
internal interface IAssignments
{
    /// <summary>
    ///     Refuses unless the caller may assign <paramref name="assigneeId" /> to the tasks of <paramref name="teamId" />:
    ///     <see cref="Refusal.AssignmentNotAllowed" />, <see cref="Refusal.GuestCannotBeAssigned" />,
    ///     <see cref="Refusal.AssigneeNotInTeam" /> or <see cref="Refusal.UnknownPerson" />.
    /// </summary>
    Task RequireAsync(long teamId, long assigneeId, CancellationToken cancellationToken);
}
