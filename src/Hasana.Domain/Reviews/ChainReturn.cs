namespace Hasana.Domain.Reviews;

/// <summary>
///     The hand-off a task returns along when its Work review is approved and nothing on its list is missing: the person who handed it off, the team they handed it off
///     from and those whose Approve returns it.
/// </summary>
public sealed record ChainReturn(long HandOffId, long PersonId, long TeamId, IReadOnlySet<long> Approvers);
