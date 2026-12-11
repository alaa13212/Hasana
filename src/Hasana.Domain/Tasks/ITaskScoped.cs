namespace Hasana.Domain.Tasks;

/// <summary>An entity that belongs to one task.</summary>
public interface ITaskScoped
{
    /// <summary>The id of the task the entity belongs to.</summary>
    long TaskId { get; }
}
