using Hasana.Application.Projects;
using Hasana.Application.Sections;

namespace Hasana.Server.Client.Selecting;

/// <summary>The page a Selection is on, whose sections its tasks move between.</summary>
/// <param name="Sections">The sections, by the names they show.</param>
public sealed record SelectionPlace(IReadOnlyList<PlaceSection> Sections)
{
    /// <summary>The id of the project the page shows; null on My Tasks, whose sections are the person's own.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The page of the project <paramref name="detail" />, whose tasks in no section are under <paramref name="noSection" />.</summary>
    public static SelectionPlace Of(ProjectDetail detail, string noSection) =>
        new([new PlaceSection(null, noSection), .. detail.Sections.Where(section => section is { Id: not null, IsBeingAdded: false }).Select(PlaceSectionOf)]) { ProjectId = detail.Id };

    private static PlaceSection PlaceSectionOf(SectionView section) => new(section.Id, section.Name!);
}
