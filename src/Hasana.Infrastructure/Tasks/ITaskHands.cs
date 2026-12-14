using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Moves tasks between people, teams and Intake, and reports who may be assigned.</summary>
internal interface ITaskHands
{
    /// <summary>Whether the caller may assign people to the tasks of <paramref name="teamId" />.</summary>
    Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The active people the caller may assign to the tasks of <paramref name="teamId" />, ordered by name; none when the caller may not assign.</summary>
    Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Every team with its active people who are not Guests, by name.</summary>
    Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(CancellationToken cancellationToken);

    /// <summary>Executes <paramref name="intention" />, checking rights, closed-task rules, Intake, Request chain, Followers, Activity history and Notices.</summary>
    Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken);
}
