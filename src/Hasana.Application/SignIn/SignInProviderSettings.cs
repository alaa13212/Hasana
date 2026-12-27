using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;

namespace Hasana.Application.SignIn;

/// <summary>How the workspace's people sign in, as a workspace admin sees it; no provider when none is connected.</summary>
/// <param name="CanTurnPasswordSignInOff">Whether the admin asking has signed in through the connected provider.</param>
/// <param name="IsPasswordForAdminsOnly">Whether, where passwords are on, they sign in only workspace admins, and only while the provider fails.</param>
public sealed record SignInProviderSettings(ConnectedProvider? Provider, bool IsPasswordSignInOn, bool CanTurnPasswordSignInOff, bool IsPasswordForAdminsOnly = false)
{
    /// <summary>How people sign in through <paramref name="provider" />, null when none is connected.</summary>
    public static SignInProviderSettings From(SignInProvider? provider, SignInSettingsReadout readout) => new(
        provider is null ? null : ConnectedProvider.From(provider, readout.HasRefreshTokens),
        SignInProvider.IsPasswordSignInOn(provider),
        provider is not null && readout.Admin.ProviderSubject is not null,
        readout.TeamSource == TeamSource.ProviderGroups);

    /// <summary>The settings with password sign-in on or off.</summary>
    public SignInProviderSettings WithPasswordSignIn(bool isOn) => this with { IsPasswordSignInOn = isOn };
}

/// <summary>The admin asking, whether the provider's sign-ins bring refresh tokens, and where memberships come from.</summary>
public readonly record struct SignInSettingsReadout(Person Admin, bool HasRefreshTokens, TeamSource TeamSource);
