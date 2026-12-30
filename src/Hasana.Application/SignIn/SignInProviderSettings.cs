using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;

namespace Hasana.Application.SignIn;

/// <summary>How the workspace's people sign in, as a workspace admin sees it; no provider when none is connected.</summary>
/// <param name="CanTurnPasswordSignInOff">Whether the admin asking has signed in through the connected provider.</param>
/// <param name="IsPasswordForAdminsOnly">Whether, where passwords are on, they sign in only workspace admins, and only while the provider fails.</param>
public sealed record SignInProviderSettings(ConnectedProvider? Provider, bool IsPasswordSignInOn, bool CanTurnPasswordSignInOff, bool IsPasswordForAdminsOnly = false)
{
    /// <summary>How many active people have a password and no account at the provider.</summary>
    public int PasswordOnlyCount { get; init; }

    /// <summary>How many active people have an account at the provider and no password.</summary>
    public int ProviderOnlyCount { get; init; }

    /// <summary>What keeps the provider connected; empty when it can be disconnected.</summary>
    public IReadOnlyList<Refusal> DisconnectRefusals { get; init; } = [];

    /// <summary>How people sign in through <paramref name="provider" />, null when none is connected.</summary>
    public static SignInProviderSettings From(SignInProvider? provider, SignInSettingsReadout readout) => new(
        provider is null ? null : ConnectedProvider.From(provider, readout.HasRefreshTokens),
        SignInProvider.IsPasswordSignInOn(provider),
        provider is not null && readout.Admin.ProviderSubject is not null,
        readout.TeamSource == TeamSource.ProviderGroups)
    {
        PasswordOnlyCount = readout.People.PasswordOnlyCount,
        ProviderOnlyCount = readout.People.ProviderOnlyCount,
        DisconnectRefusals = provider is null ? [] : ListDisconnectRefusals(provider, readout).ToList(),
    };

    /// <summary>The settings with password sign-in on or off.</summary>
    public SignInProviderSettings WithPasswordSignIn(bool isOn) => this with { IsPasswordSignInOn = isOn };

    private static IEnumerable<Refusal> ListDisconnectRefusals(SignInProvider provider, SignInSettingsReadout readout)
    {
        if (provider.IsPasswordSignInOff)
            yield return Refusal.DisconnectNeedsPasswordSignIn;
        if (readout.TeamSource == TeamSource.ProviderGroups)
            yield return Refusal.DisconnectNeedsHasanaTeams;
        if (!readout.People.HasAdminWithPassword)
            yield return Refusal.DisconnectNeedsAdminPassword;
    }
}

/// <summary>The admin asking, whether the provider's sign-ins bring refresh tokens, where memberships come from, and how people can sign in.</summary>
public readonly record struct SignInSettingsReadout(Person Admin, bool HasRefreshTokens, TeamSource TeamSource, SignInCounts People);

/// <summary>How many active people have only a password, how many only an account at the provider, and whether an active workspace admin has a password.</summary>
public readonly record struct SignInCounts(int PasswordOnlyCount, int ProviderOnlyCount, bool HasAdminWithPassword);
