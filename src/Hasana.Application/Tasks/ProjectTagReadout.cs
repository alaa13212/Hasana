namespace Hasana.Application.Tasks;

/// <summary>What is read beside a tag on a project's list to show it.</summary>
/// <param name="OtherProjectNames">The names of the other projects that list it and the caller may read.</param>
/// <param name="IsInUnreadableProjects">Whether projects the caller may not read list it too.</param>
public readonly record struct ProjectTagReadout(IReadOnlyList<string> OtherProjectNames, bool IsInUnreadableProjects);
