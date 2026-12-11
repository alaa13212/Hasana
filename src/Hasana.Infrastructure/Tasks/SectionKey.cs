namespace Hasana.Infrastructure.Tasks;

/// <summary>A project's section, or the tasks in no section when <see cref="SectionId" /> is null.</summary>
internal readonly record struct SectionKey(long ProjectId, long? SectionId);
