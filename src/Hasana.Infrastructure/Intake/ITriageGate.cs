using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Intake;

/// <summary>Where the caller's actions on an Intake item are checked against <see cref="TriageRule" />.</summary>
internal interface ITriageGate
{
    /// <summary>Whether <paramref name="task" /> waits in an Intake the caller triages.</summary>
    Task<bool> MayTriageAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="task" /> waits in an Intake the caller may claim it from.</summary>
    Task<bool> MayClaimAsync(TaskItem task, CancellationToken cancellationToken);
}
