namespace Hasana.Application.Tasks;

/// <summary>What one of a task's dates becomes.</summary>
public sealed class DateUpdate
{
    /// <summary>The new date, or null to clear it.</summary>
    public DateOnly? Date { get; set; }

    public DateUpdate()
    {
    }

    public DateUpdate(DateOnly? date) => Date = date;
}
