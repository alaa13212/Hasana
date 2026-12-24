using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <summary>The sign-in a session, or an agent connection allowed from it, came from, which its re-checks test.</summary>
/// <param name="Method">How the person signed in.</param>
/// <param name="ProviderRefreshToken">The sign-in provider's refresh token held for the re-checks, or null when none is.</param>
public readonly record struct SessionSignIn(SignInMethod Method, string? ProviderRefreshToken = null);
