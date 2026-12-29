using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Tasks;

/// <summary>When an agent names a Due date while it assigns a task: always for one it gives a person out of an Intake, and never for any other.</summary>
internal static class AgentDueDate
{
    /// <summary>Why an agent may not name <paramref name="due" />, null for no Due date, for a task that it gives a person out of an Intake when <paramref name="isTakenFromIntake" />; null when it may.</summary>
    public static Refusal? RefusalOf(bool isTakenFromIntake, DateOnly? due) => (isTakenFromIntake, due) switch
    {
        (true, null) => Refusal.IntakeAssignmentNeedsDueDate,
        (false, not null) => Refusal.AgentDueDateOnlyFromIntake,
        _ => null,
    };

    /// <summary>Refuses with what <see cref="RefusalOf" /> answers, if anything.</summary>
    public static void Require(bool isTakenFromIntake, DateOnly? due)
    {
        if (RefusalOf(isTakenFromIntake, due) is { } refusal)
            throw new RefusedException(refusal);
    }
}
