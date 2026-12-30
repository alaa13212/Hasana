using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Agents;

[RemoteService]
[SecretAnswer]
public interface IAgentConsentService
{
    /// <summary>
    ///     The client and return address a request names. Refuses with <see cref="Refusal.UnknownAgentClient" />,
    ///     <see cref="Refusal.UnreadableClientMetadata" />, <see cref="Refusal.UnregisteredReturnAddress" /> or
    ///     <see cref="Refusal.BlockedAgentClient" />, and then nothing may send the person to the address.
    /// </summary>
    Task<ConsentView> DescribeAsync(AuthorizationQuery request, CancellationToken cancellationToken);

    /// <summary>
    ///     Connects the client with the access chosen: the address to send the browser to next, which is the client's, or
    ///     the sign-in provider's for a person signed in through it. Refuses with <see cref="Refusal.AgentPersonChanged" /> when
    ///     the caller is not the person <see cref="DescribeAsync" /> named.
    /// </summary>
    Task<string> ApproveAsync(ApproveAgentForm form, CancellationToken cancellationToken);

    /// <summary>The address that takes the browser back to the client with the person's refusal.</summary>
    Task<string> DenyAsync(AuthorizationQuery request, CancellationToken cancellationToken);
}
