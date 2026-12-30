namespace Hasana.Application.SignIn;

/// <summary>The provider sign-in the current browser started and has not finished; on the server only.</summary>
public interface IPendingProviderSignIn
{
    /// <summary>Keeps <paramref name="ticket" /> in this browser until the provider sends it back, without its <see cref="ProviderSignInTicket.ReturnPath" /> when a browser would not take it with that.</summary>
    void Keep(ProviderSignInTicket ticket);

    /// <summary>The ticket this browser kept, removed so it is used once; null when it has none.</summary>
    ProviderSignInTicket? Take();
}
