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
    public static ProjectDetail WithRow(this ProjectDetail detail, RowChange change) => detail.Holding(detail.Sections.WithRow(change));

    /// <summary>The project with the tasks <paramref name="form" /> names together in their new place; the same one when it does not show that place or a sort decides it.</summary>
    public static ProjectDetail WithTasksMoved(this ProjectDetail detail, IReadOnlyList<long> taskIds, INeighbourMove form) =>
        detail.Sort == TaskSort.Position ? detail.Holding(detail.Sections.WithTasksMoved(taskIds, form)) : detail;

    /// <summary>The project with <paramref name="added" /> at the end of the section with <paramref name="sectionId" />, or of the tasks in none.</summary>
    public static ProjectDetail WithTaskAdded(this ProjectDetail detail, long? sectionId, TaskRow added) => detail.Holding(detail.Sections.WithTaskAdded(sectionId, added));

    /// <summary>The project with the section <paramref name="form" /> names in its new place.</summary>
    public static ProjectDetail WithSectionMoved(this ProjectDetail detail, MoveSectionForm form) => detail.Holding(detail.Sections.WithSectionMoved(form));

    /// <summary>The project with the section <paramref name="form" /> names under its new name.</summary>
    public static ProjectDetail WithSectionRenamed(this ProjectDetail detail, RenameSectionForm form) => detail.Holding(detail.Sections.WithSectionRenamed(form));
}
