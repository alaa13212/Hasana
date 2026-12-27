using Hasana.Application.Tasks;

namespace Hasana.Application.Workload;

/// <summary>
///     A team's Intake on its Workload: the dated tasks waiting in it that the reader may read and that span the weeks shown, earliest first, and whether
///     the reader triages it or claims from it.
/// </summary>
public sealed record WorkloadIntake(IReadOnlyList<WorkloadTask> Tasks, TriageRights Triage)
{
    /// <summary>The Intake with <paramref name="tasks" /> in place of its own.</summary>
    public WorkloadIntake WithTasks(IReadOnlyList<WorkloadTask> tasks) => this with { Tasks = tasks };
}
