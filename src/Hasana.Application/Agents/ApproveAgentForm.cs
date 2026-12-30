using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>A person's approval of a client as their agent.</summary>
public sealed record ApproveAgentForm
{
    public AuthorizationQuery Request { get; set; } = new();

    /// <summary>The id of the person the consent page named.</summary>
    public long PersonId { get; set; }

    [DefinedValue(Refusal.UnknownAgentAccess)]
    public AgentAccess Access { get; set; } = AgentAccess.ReadOnly;

    /// <summary>The address the browser reaches Hasana at, which the sign-in provider sends it back under.</summary>
    public string HasanaAddress { get; set; } = string.Empty;
}
