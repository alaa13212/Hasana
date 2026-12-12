using Hasana.Application.Sections;
using Hasana.Domain.Extensions;
using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A view's sections with the closed tasks taken out into one Done group.</summary>
/// <param name="Sections">The sections in order, each holding only its open tasks.</param>
/// <param name="Done">The closed tasks of every section, in the order the sections list them.</param>
public sealed record DoneSplit(IReadOnlyList<SectionView> Sections, IReadOnlyList<TaskRow> Done)
{
    /// <summary>The split of <paramref name="sections" /> when <paramref name="isGrouped" />; otherwise the sections as they are and no Done group.</summary>
    public static DoneSplit Of(IReadOnlyList<SectionView> sections, bool isGrouped) => isGrouped
        ? new DoneSplit(
            sections.Select(section => section with { Tasks = section.Tasks.Where(task => !task.Status.IsClosed()).ToList() }).ToList(),
            sections.SelectMany(section => section.Tasks).Where(task => task.Status.IsClosed()).ToList())
        : new DoneSplit(sections, []);
}
