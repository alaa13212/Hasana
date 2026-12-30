namespace Hasana.Application.AuthenticatorCodes;

/// <summary>The cheap question every authenticated call asks: is the session's person held back until they add an authenticator code.</summary>
public interface IAuthenticatorCodeGate
{
    /// <summary>The header of an answer that tells the browser its call was held back until its person adds an authenticator code.</summary>
    const string HELD_BACK_HEADER = "X-Hasana-Authenticator-Code-Needed";

    /// <summary>Whether the session's person must add an authenticator code first; one query when the workspace does not require codes.</summary>
    Task<bool> MustAddAsync(CancellationToken cancellationToken);
}
