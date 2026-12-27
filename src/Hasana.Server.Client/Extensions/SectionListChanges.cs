using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>The sections of a project or of a task's subtasks as they stand once a change of the person's is made, before the server says so.</summary>
public static class SectionListChanges
{
    /// <summary>The sections with <paramref name="change" /> made to its task.</summary>
    public static IReadOnlyList<SectionView> WithRow(this IReadOnlyList<SectionView> sections, RowChange change) =>
        change.IsRemoval
            ? sections.Changing(section => section.Without([change.TaskId]))
            : sections.Changing(section => section.Holding(section.Tasks.Select(change.MadeTo).ToList()));

    /// <summary>The sections with the tasks with <paramref name="taskIds" /> together in the place <paramref name="form" /> names; the same ones when they do not show that place.</summary>
    public static IReadOnlyList<SectionView> WithTasksMoved(this IReadOnlyList<SectionView> sections, IReadOnlyList<long> taskIds, INeighbourMove form)
    {
        List<TaskRow> moving = sections.SelectMany(section => section.Tasks).Where(task => taskIds.Contains(task.Id)).ToList();
        if (moving.Count == 0 || sections.All(section => section.Id != form.SectionId))
            return sections;

        return sections.Changing(section =>
        {
            SectionView left = section.Without(taskIds);
            return section.Id == form.SectionId ? left.Holding(left.Tasks.WithInserted(moving, form)) : left;
        });
    }

    /// <summary>The sections with <paramref name="added" /> at the end of the one with <paramref name="sectionId" />, or of the tasks in none.</summary>
    public static IReadOnlyList<SectionView> WithTaskAdded(this IReadOnlyList<SectionView> sections, long? sectionId, TaskRow added) =>
        sections.Changing(section => section.Id == sectionId ? section.Holding([.. section.Tasks, added]) : section);

    /// <summary>The sections with the one <paramref name="form" /> names in its new place.</summary>
    public static IReadOnlyList<SectionView> WithSectionMoved(this IReadOnlyList<SectionView> sections, MoveSectionForm form)
    {
        List<SectionView> ordered = sections.ToList();
        int from = ordered.FindIndex(section => section.Id == form.SectionId);
        if (from < 0)
            return sections;

        SectionView moved = ordered[from];
        ordered.RemoveAt(from);
        int first = ordered.FindIndex(section => section.Id is not null);
        ordered.Insert(Math.Clamp(from + form.Places, first < 0 ? ordered.Count : first, ordered.Count), moved);
        return ordered;
    }

    /// <summary>The sections with the one <paramref name="form" /> names under its new name.</summary>
    public static IReadOnlyList<SectionView> WithSectionRenamed(this IReadOnlyList<SectionView> sections, RenameSectionForm form) =>
        sections.Changing(section => section.Id == form.SectionId ? section.Renamed(form.Name.Trim()) : section);

    /// <summary>The sections with <paramref name="added" /> after the last one.</summary>
    public static IReadOnlyList<SectionView> WithSectionAdded(this IReadOnlyList<SectionView> sections, SectionView added) => [.. sections, added];

    /// <summary>The sections without the one with <paramref name="sectionId" />, whose tasks go after those in no section.</summary>
    public static IReadOnlyList<SectionView> WithSectionRemoved(this IReadOnlyList<SectionView> sections, long sectionId)
    {
        IReadOnlyList<TaskRow> held = sections.FirstOrDefault(section => section.Id == sectionId)?.Tasks ?? [];
        return sections.Where(section => section.Id != sectionId).ToList().Changing(section => section.Id is null ? section.Holding([.. section.Tasks, .. held]) : section);
    }

    private static List<SectionView> Changing(this IReadOnlyList<SectionView> sections, Func<SectionView, SectionView> change) => sections.Select(change).ToList();

    private static List<TaskRow> WithInserted(this IReadOnlyList<TaskRow> tasks, IReadOnlyList<TaskRow> moving, INeighbourMove form)
    {
        List<TaskRow> placed = tasks.ToList();
        int neighbour = placed.FindIndex(task => task.Id == form.NeighbourId);
        placed.InsertRange(neighbour < 0 ? placed.Count : neighbour + (form.IsAfterNeighbour ? 1 : 0), moving);
        return placed;
    }
}
