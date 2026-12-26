using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>A project's tasks as they stand once a change of the person's is made, before the server says so.</summary>
public static class ProjectDetailChanges
{
    /// <summary>The project with <paramref name="change" /> made to its task.</summary>
    public static ProjectDetail WithRow(this ProjectDetail detail, RowChange change) => detail.Changing(section => section.Holding(section.Tasks.Select(change.MadeTo).ToList()));

    /// <summary>The project with the tasks <paramref name="form" /> names together in their new place; the same one when it does not show that place or a sort decides it.</summary>
    public static ProjectDetail WithTasksMoved(this ProjectDetail detail, IReadOnlyList<long> taskIds, INeighbourMove form)
    {
        List<TaskRow> moving = detail.Sections.SelectMany(section => section.Tasks).Where(task => taskIds.Contains(task.Id)).ToList();
        if (detail.Sort != TaskSort.Position || moving.Count == 0 || detail.Sections.All(section => section.Id != form.SectionId))
            return detail;

        return detail.Changing(section =>
        {
            SectionView left = section.Without(taskIds);
            return section.Id == form.SectionId ? left.Holding(left.Tasks.WithInserted(moving, form)) : left;
        });
    }

    /// <summary>The project with <paramref name="added" /> at the end of the section with <paramref name="sectionId" />, or of the tasks in none.</summary>
    public static ProjectDetail WithTaskAdded(this ProjectDetail detail, long? sectionId, TaskRow added) =>
        detail.Changing(section => section.Id == sectionId ? section.Holding([.. section.Tasks, added]) : section);

    /// <summary>The project with the section <paramref name="form" /> names in its new place.</summary>
    public static ProjectDetail WithSectionMoved(this ProjectDetail detail, MoveSectionForm form)
    {
        List<SectionView> sections = detail.Sections.ToList();
        int from = sections.FindIndex(section => section.Id == form.SectionId);
        if (from < 0)
            return detail;

        SectionView moved = sections[from];
        sections.RemoveAt(from);
        int first = sections.FindIndex(section => section.Id is not null);
        sections.Insert(Math.Clamp(from + form.Places, first < 0 ? sections.Count : first, sections.Count), moved);
        return detail.Holding(sections);
    }

    /// <summary>The project with the section <paramref name="form" /> names under its new name.</summary>
    public static ProjectDetail WithSectionRenamed(this ProjectDetail detail, RenameSectionForm form) =>
        detail.Changing(section => section.Id == form.SectionId ? section.Renamed(form.Name.Trim()) : section);

    private static ProjectDetail Changing(this ProjectDetail detail, Func<SectionView, SectionView> change) => detail.Holding(detail.Sections.Select(change).ToList());

    private static List<TaskRow> WithInserted(this IReadOnlyList<TaskRow> tasks, IReadOnlyList<TaskRow> moving, INeighbourMove form)
    {
        List<TaskRow> placed = tasks.ToList();
        int neighbour = placed.FindIndex(task => task.Id == form.NeighbourId);
        placed.InsertRange(neighbour < 0 ? placed.Count : neighbour + (form.IsAfterNeighbour ? 1 : 0), moving);
        return placed;
    }
}
