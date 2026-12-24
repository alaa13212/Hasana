namespace Hasana.Infrastructure.Projects;

/// <summary>The ids of the projects to be read, and of the people who would read them.</summary>
internal readonly record struct ReadingRequest(IReadOnlyCollection<long> ProjectIds, IReadOnlyCollection<long> PersonIds);
