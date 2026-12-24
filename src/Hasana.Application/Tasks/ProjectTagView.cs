using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A tag on a project's list, with the names of the other projects that list it and the caller may read, and whether projects
///     the caller may not read list it too.
/// </summary>
public sealed record ProjectTagView(long Id, string Name, TagColour Colour, IReadOnlyList<string> OtherProjectNames, bool IsInUnreadableProjects) : INamed
{
    /// <summary>The view of <paramref name="tag" /> with what <paramref name="readout" /> read of the other projects that list it.</summary>
    public static ProjectTagView From(Tag tag, ProjectTagReadout readout) => new(tag.Id, tag.Name, tag.Colour, readout.OtherProjectNames, readout.IsInUnreadableProjects);
}
