namespace Hasana.Application.Tasks;

/// <summary>What taking a task out of a project asks: the task and the project.</summary>
public sealed class RemoveHomeForm
{
    public long TaskId { get; set; }

    public long ProjectId { get; set; }
}
