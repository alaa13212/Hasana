namespace Hasana.Application.Tasks;

/// <summary>What setting or clearing a task's Requested date or Start date asks.</summary>
public sealed class TaskDateForm
{
    public long TaskId { get; set; }

    /// <summary>The date asked for, or null to clear it.</summary>
    public DateOnly? Date { get; set; }
}
