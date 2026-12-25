namespace Hasana.Application.SignIn;

/// <summary>How the workspace's people sign in, as a workspace admin sees it; no provider when none is connected.</summary>
/// <param name="CanTurnPasswordSignInOff">Whether the admin asking has signed in through the connected provider.</param>
/// <param name="IsPasswordForAdminsOnly">Whether, where passwords are on, they sign in only workspace admins, and only while the provider fails.</param>
public sealed record SignInProviderSettings(ConnectedProvider? Provider, bool IsPasswordSignInOn, bool CanTurnPasswordSignInOff, bool IsPasswordForAdminsOnly = false);
