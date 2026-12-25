namespace Hasana.Infrastructure.Intake;

/// <summary>What the caller may do to some tasks as Intake items.</summary>
/// <param name="TriagedIds">The ids of those in an Intake they triage.</param> <param name="ClaimableIds">The ids of those they may claim.</param>
internal sealed record IntakeRights(IReadOnlySet<long> TriagedIds, IReadOnlySet<long> ClaimableIds);
