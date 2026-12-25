using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Intake;

/// <summary>Where the caller's actions on an Intake item are checked against <see cref="TriageRule" />.</summary>
internal interface ITriageGate
{
    /// <summary>Whether <paramref name="task" /> waits in an Intake the caller triages.</summary>
    Task<bool> MayTriageAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="task" /> waits in an Intake the caller may claim it from.</summary>
    Task<bool> MayClaimAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Which of <paramref name="tasks" /> those two say yes for, in the same queries however many there are.</summary>
    Task<IntakeRights> ReadRightsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);
}
