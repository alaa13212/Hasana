namespace Hasana.Application.Tasks;

/// <summary>What adding several subtasks asks: the task they go under, the section there, their names and, if they have them from the start, their assignee and Due date.</summary>
public sealed class NewSubtasksForm : TaskNamesFormBase
{
    public long ParentId { get; set; }

    /// <summary>The id of the parent's section the subtasks go in; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The id of the person of the owning team the subtasks are assigned to; null for nobody.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The Due date of the subtasks; null for none.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>A subtask for each of <paramref name="names" />, where <paramref name="placed" /> puts its one.</summary>
    public static NewSubtasksForm Of(NewSubtaskForm placed, List<string> names) =>
        new() { ParentId = placed.ParentId, SectionId = placed.SectionId, AssigneeId = placed.AssigneeId, DueDate = placed.DueDate, Names = names };
}
