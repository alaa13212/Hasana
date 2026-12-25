namespace Hasana.Application.Tasks;

/// <summary>What quick add of several tasks asks: what <see cref="QuickAddForm" /> does, with a name for each task.</summary>
public sealed class QuickAddManyForm : TaskNamesFormBase
{
    public long ProjectId { get; set; }

    /// <summary>The id of the section the tasks go in; null for no section.</summary>
    public long? SectionId { get; set; }

    /// <summary>The Due date of tasks that are the caller's own from the start; null for tasks with no date that nobody is assigned.</summary>
    public DateOnly? OwnDueDate { get; set; }

    /// <summary>A task for each of <paramref name="names" />, where <paramref name="placed" /> puts its one.</summary>
    public static QuickAddManyForm Of(QuickAddForm placed, List<string> names) =>
        new() { ProjectId = placed.ProjectId, SectionId = placed.SectionId, OwnDueDate = placed.OwnDueDate, Names = names };
}
