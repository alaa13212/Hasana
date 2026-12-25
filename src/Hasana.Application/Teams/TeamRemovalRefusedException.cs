using Hasana.Application.Refusals;

namespace Hasana.Application.Teams;

/// <summary>A team refused to be deleted or retired for what it still has, at least one thing.</summary>
public sealed class TeamRemovalRefusedException(TeamRemovalRefusal refusal) : RefusedException(refusal.Reason)
{
    public TeamRemovalRefusal Refusal { get; } = refusal;
}
