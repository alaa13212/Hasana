namespace Hasana.Application.Forms;

/// <summary>What opening a Form on a task asks: the task, and the key of the Form's link.</summary>
public sealed class TaskFormQuery
{
    public long TaskId { get; set; }

    public Guid Key { get; set; }
}
