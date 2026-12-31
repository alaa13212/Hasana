using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>One step of a task's way: the status it stands for, or an Intake, and whether the task is there, past it or not there yet.</summary>
public sealed record LifecycleStep(WorkStatus Status, LifecycleStand Stand)
{
    /// <summary>Whether the step is the wait in a team's Intake.</summary>
    public bool IsIntake { get; init; }
}
