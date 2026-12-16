namespace Hasana.Domain.Reviews;

/// <summary>The date a verdict or decision is wanted by, and how many working days it allows.</summary>
public readonly record struct ReviewDue(DateOnly Date, int WorkingDays)
{
    /// <summary>How many working days a Review due date allows when the Author names none.</summary>
    public const int DEFAULT_WORKING_DAYS = 2;
}
