namespace Hasana.Application.SignIn;

/// <summary>A session that is due its re-check.</summary>
/// <param name="PersonId">The person the session belongs to.</param>
/// <param name="SignIn">The sign-in the session came from.</param>
public readonly record struct SessionToRecheck(long PersonId, SessionSignIn SignIn);
