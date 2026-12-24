namespace Hasana.Infrastructure.MyWork;

/// <summary>A queued end of the time a removed My Tasks section can be put back.</summary>
internal sealed record MyTaskSectionExpiry(long SectionId);
