namespace Hasana.Infrastructure.Projects;

/// <summary>One page of projects that owe a Status update, and the id to read the next page after; null when no page follows.</summary>
internal sealed record StatusOwingPage(IReadOnlyList<ProjectOwing> Owing, long? NextAfter);
