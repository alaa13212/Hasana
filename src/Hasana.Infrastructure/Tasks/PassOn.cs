namespace Hasana.Infrastructure.Tasks;

/// <summary>
///     Tasks that leave the project that owns them for the lowest-numbered other project that lists them, deleted ones too unless skipped; a Milestone
///     goes to the lowest-numbered such Delivery project, if one lists it. A job, which has no session, names who a change the pass-on makes is recorded as.
/// </summary>
internal readonly record struct PassOn(long FromProjectId, IReadOnlyList<long> TaskIds, bool IsDeletedProjectSkipped, long? JobActorId = null);
