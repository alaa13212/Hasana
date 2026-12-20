using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent updating a project asks, each part left out to keep it: the Overview text, with <c>PreviousDescription</c> the
///     description <c>get_project</c> gave, <c>OwnerId</c>, the Project owner, 0 for none, and a Delivery project's <c>Start</c> date and
///     <c>TargetFinish</c>, each with its date left out to clear it.
/// </summary>
public sealed record AgentProjectUpdate(long ProjectId, string? Description = null, string? PreviousDescription = null, long? OwnerId = null)
{
    public DateUpdate? Start { get; init; }

    public DateUpdate? TargetFinish { get; init; }
}
