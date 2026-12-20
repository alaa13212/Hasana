namespace Hasana.Domain.Tasks;

/// <summary>Why a task cannot hold a Start date.</summary>
public enum StartDateFault
{
    None,
    InIntake,
    NoDueDate,
    AfterDueDate,
    Milestone,
}
