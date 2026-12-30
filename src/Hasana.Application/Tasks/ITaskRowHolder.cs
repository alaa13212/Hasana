namespace Hasana.Application.Tasks;

/// <summary>A row of a list that shows a task with more beside it.</summary>
public interface ITaskRowHolder
{
    /// <summary>The task the row shows.</summary>
    TaskRow Task { get; }
}
