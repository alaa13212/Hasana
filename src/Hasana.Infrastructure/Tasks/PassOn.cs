namespace Hasana.Infrastructure.Tasks;

/// <summary>Tasks that leave the project that owns them for the lowest-numbered other project that lists them, deleted ones too unless skipped.</summary>
internal readonly record struct PassOn(long FromProjectId, IReadOnlyList<long> TaskIds, bool IsDeletedProjectSkipped);
