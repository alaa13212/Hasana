using Hasana.Domain.People;
using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <param name="Person">The person this browser's session belongs to, or null when it has none.</param>
/// <param name="CanResetPassword">Whether the install sends email, so a forgotten password can be reset.</param>
/// <param name="IsPasswordForAdminsOnly">Whether a password signs in only workspace admins, and only while the provider fails.</param>
public sealed record SignInState(
    bool IsSetUp,
    SignedInPerson? Person,
    bool CanResetPassword,
    bool IsPasswordSignInOn = true,
    bool IsProviderConnected = false,
    bool ShouldAddAuthenticatorCode = false,
    bool IsPasswordForAdminsOnly = false)
{
    /// <summary>The state for <paramref name="person" />, null when the browser has no session.</summary>
    public static SignInState From(Person? person, SignInStateReadout readout) => new(
        readout.IsSetUp,
        person is null ? null : SignedInPerson.From(person),
        readout.CanSendEmail,
        SignInProvider.IsPasswordSignInOn(readout.Provider),
        readout.Provider is not null,
        readout.ShouldAddAuthenticatorCode,
        readout.IsPasswordForAdminsOnly);
}

/// <summary>What is read beside a person for how they sign in: the connected provider, null for none, and what the install and its settings ask.</summary>
public readonly record struct SignInStateReadout(bool IsSetUp, SignInProvider? Provider, bool CanSendEmail, bool ShouldAddAuthenticatorCode, bool IsPasswordForAdminsOnly);
