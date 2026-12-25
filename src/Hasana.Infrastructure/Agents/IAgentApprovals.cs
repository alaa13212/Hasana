using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.Agents;

/// <summary>Checks what a client asks for and turns a person's approval of it into an authorization code.</summary>
internal interface IAgentApprovals
{
    /// <summary>
    ///     The client and return address of <paramref name="request" />; refuses when either cannot be trusted, with the
    ///     reasons <see cref="IAgentConsentService.DescribeAsync" /> names.
    /// </summary>
    Task<AuthorizationCheck> CheckAsync(AuthorizationQuery request, CancellationToken cancellationToken);

    /// <summary>
    ///     The address that takes the browser back to the client with a code for <paramref name="approval" />, made in a
    ///     session that came from <paramref name="signIn" />, or with what is wrong with its request; refuses with <see cref="Refusal.PersonDeactivated" />,
    ///     and with <see cref="Refusal.SessionEndedBySecurityChange" /> when the sign-in is from before the person's password was last reset or their authenticator code last added or removed.
    /// </summary>
    Task<string> IssueAsync(AgentApproval approval, SessionSignIn signIn, CancellationToken cancellationToken);

    /// <summary><paramref name="to" /> with the client's state, the issuer and an OAuth error added.</summary>
    string FaultAddress(ClientReturn to, OAuthException fault);
}
