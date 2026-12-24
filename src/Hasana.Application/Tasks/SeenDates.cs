namespace Hasana.Application.Tasks;

/// <summary>The dates a task had when the caller began to change them; null for one it had not.</summary>
public sealed class SeenDates
{
    public DateOnly? Start { get; set; }

    public DateOnly? Due { get; set; }

    public SeenDates()
    {
    }

    public SeenDates(TaskRow task) => (Start, Due) = (task.StartDate, task.DueDate);
}
