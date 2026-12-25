using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task to list in a project, in the section with <paramref name="SectionId" />; null for none named.</summary>
internal readonly record struct SectionListing(TaskItem Task, long ProjectId, long? SectionId);
