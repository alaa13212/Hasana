namespace Hasana.Application.Tasks;

/// <summary>What adding several subtasks asks: the task they go under, the section there and their names.</summary>
public sealed class NewSubtasksForm : TaskNamesFormBase
{
    public long ParentId { get; set; }

    /// <summary>The id of the parent's section the subtasks go in; null for no section.</summary>
    public long? SectionId { get; set; }
}
