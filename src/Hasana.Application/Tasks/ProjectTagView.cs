using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>
///     A tag on a project's list, with the names of the other projects that list it and the caller may read, and whether projects
///     the caller may not read list it too.
/// </summary>
public sealed record ProjectTagView(long Id, string Name, TagColour Colour, IReadOnlyList<string> OtherProjectNames, bool IsInUnreadableProjects);
