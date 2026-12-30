using Hasana.Application.Refusals;

namespace Hasana.Application.Projects;

/// <summary>A change of a project refused until the caller confirms it knowing of everyone in <paramref name="losses" />.</summary>
public sealed class UnconfirmedStandingLossException(IReadOnlyList<StandingLoss> losses) : RefusedException(Refusal.StandingLossNotConfirmed)
{
    /// <summary>Everyone who would lose something, ordered by name.</summary>
    public IReadOnlyList<StandingLoss> Losses { get; } = losses;
}
