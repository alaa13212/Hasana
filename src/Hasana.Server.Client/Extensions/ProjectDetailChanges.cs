using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Selecting;

namespace Hasana.Server.Client.Extensions;

/// <summary>A project's tasks as they stand once a change of the person's is made, before the server says so.</summary>
public static class ProjectDetailChanges
{
    /// <summary>The project with <paramref name="change" /> made to its task.</summary>
    public static ProjectDetail WithRow(this ProjectDetail detail, RowChange change) => detail.Holding(detail.Sections.WithRow(change))
        .Holding(detail.Parents.Select(parent => parent.Holding(change.IsRemoval ? parent.Subtasks.Without(row => row.Id == change.TaskId) : parent.Subtasks.Select(change.MadeTo).ToList())).ToList());

    /// <summary>The project with the subtasks of the task <paramref name="form" /> names expanded or folded.</summary>
    public static ProjectDetail WithSubtasksExpanded(this ProjectDetail detail, ExpandSubtasksForm form) =>
        detail.Holding(detail.Parents.Select(parent => parent.TaskId == form.TaskId ? parent.Expanded(form.IsExpanded) : parent).ToList());

    /// <summary>The project with <paramref name="change" /> made to its tasks, those it moves going last in a section they are not in yet.</summary>
    public static ProjectDetail WithSelection(this ProjectDetail detail, SelectionChange change)
    {
        if (change.Move is not { } move)
            return change.MadeTo(detail, WithRow);

        IEnumerable<long> there = detail.Sections.Where(section => section.Id == move.SectionId).SelectMany(section => section.Tasks).Select(task => task.Id);
        return detail.Holding(detail.Sections.WithTasksMoved(move.TaskIds.Except(there).ToList(), move));
    }

    /// <summary>The project with the tasks <paramref name="form" /> names together in their new place; the same one when it does not show that place or a sort decides it.</summary>
    public static ProjectDetail WithTasksMoved(this ProjectDetail detail, IReadOnlyList<long> taskIds, INeighbourMove form) =>
        detail.Sort == TaskSort.Position ? detail.Holding(detail.Sections.WithTasksMoved(taskIds, form)) : detail;

    /// <summary>The project with <paramref name="added" /> at the end of the section with <paramref name="sectionId" />, or of the tasks in none.</summary>
    public static ProjectDetail WithTaskAdded(this ProjectDetail detail, long? sectionId, TaskRow added) => detail.Holding(detail.Sections.WithTaskAdded(sectionId, added));

    /// <summary>The project with <paramref name="added" /> after its last section.</summary>
    public static ProjectDetail WithSectionAdded(this ProjectDetail detail, SectionView added) => detail.Holding(detail.Sections.WithSectionAdded(added));

    /// <summary>The project without the section with <paramref name="sectionId" />, whose tasks go after those in no section.</summary>
    public static ProjectDetail WithSectionRemoved(this ProjectDetail detail, long sectionId) => detail.Holding(detail.Sections.WithSectionRemoved(sectionId));

    /// <summary>The project with the section <paramref name="form" /> names in its new place.</summary>
    public static ProjectDetail WithSectionMoved(this ProjectDetail detail, MoveSectionForm form) => detail.Holding(detail.Sections.WithSectionMoved(form));

    /// <summary>The project with the section <paramref name="form" /> names under its new name.</summary>
    public static ProjectDetail WithSectionRenamed(this ProjectDetail detail, RenameSectionForm form) => detail.Holding(detail.Sections.WithSectionRenamed(form));
}
