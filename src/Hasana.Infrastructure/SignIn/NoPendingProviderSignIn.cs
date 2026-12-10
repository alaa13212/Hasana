using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The pending provider sign-in outside any browser request, such as in a command: none, and none can start.</summary>
internal sealed class NoPendingProviderSignIn : IPendingProviderSignIn
{
    public void Keep(ProviderSignInTicket ticket) =>
        throw new InvalidOperationException("Cannot start a provider sign-in outside a browser request.");

    public ProviderSignInTicket? Take() => null;
}
