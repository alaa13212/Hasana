using Hasana.Application.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Forms;

/// <summary>Which teams take tasks from the Actor only through their Offered forms.</summary>
internal interface IFormRequirement
{
    /// <summary>Whether the team with <paramref name="teamId" /> takes tasks from the Actor only through a Form.</summary>
    Task<bool> IsHeldToFormByAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     The ids of the teams that take some of <paramref name="tasks" /> from the Actor only through a Form. A person passes on without one a task assigned to them or waiting in an Intake
    ///     they triage, and nobody needs one for a Milestone.
    /// </summary>
    Task<IReadOnlySet<long>> FindRequiringTeamsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>The Forms one of which the Actor must fill in for <paramref name="task" /> to go where <paramref name="placement" /> says, by name; none when it goes there without.</summary>
    Task<IReadOnlyList<OfferedForm>> FindRequiredFormsAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken);
}
