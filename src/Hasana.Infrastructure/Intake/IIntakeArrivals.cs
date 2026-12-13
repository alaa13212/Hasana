using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Intake;

/// <summary>Where every task sent to a team's Intake by someone who does not hold it arrives.</summary>
internal interface IIntakeArrivals
{
    /// <summary>
    ///     Puts <paramref name="task" /> where <paramref name="placement" />, which names no assignee, says, keeping or setting its Requester,
    ///     recording the move and telling the team, saved with the next save. An Intake item moving to another team is a Forward,
    ///     which keeps its Suggested assignee unless the placement names one; an assignee sending their task there hands it off.
    /// </summary>
    Task SendAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken);
}
