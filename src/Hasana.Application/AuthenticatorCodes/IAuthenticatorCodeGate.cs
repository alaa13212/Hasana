namespace Hasana.Application.AuthenticatorCodes;

/// <summary>The cheap question every authenticated call asks: is the session's person held back until they add an authenticator code.</summary>
public interface IAuthenticatorCodeGate
{
    /// <summary>Whether the session's person must add an authenticator code first; one query when the workspace does not require codes.</summary>
    Task<bool> MustAddAsync(CancellationToken cancellationToken);
}
