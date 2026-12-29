namespace Hasana.Infrastructure.Projects;

/// <summary>A queued end of the time a section removed from a project can be put back.</summary>
internal sealed record RemovedSectionExpiry(long SectionId);
