using Hasana.Application.Agents;
using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Signs people in through the sign-in provider, joining each to the person with their verified email.</summary>
internal interface IProviderSignIns
{
    /// <summary>
    ///     The address that sends the browser to the provider; <paramref name="approval" /> is the agent approval the
    ///     sign-in finishes instead of starting a session, when it is one.
    /// </summary>
    Task<string> StartAsync(ProviderSignInStart start, AgentApproval? approval, CancellationToken cancellationToken);

    /// <summary>Finishes the sign-in: with the address the browser goes to next when it finished an approval.</summary>
    Task<FinishedProviderSignIn> FinishAsync(ProviderSignInFinish finish, CancellationToken cancellationToken);
}
