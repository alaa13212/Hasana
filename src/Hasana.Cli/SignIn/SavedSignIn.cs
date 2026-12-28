namespace Hasana.Cli.SignIn;

/// <summary>The connection the CLI holds: the Hasana it is with, its client there, its tokens now and what they allow.</summary>
internal sealed record SavedSignIn(string Address, string ClientId, string AccessToken, DateTimeOffset ExpiresAt, string RefreshToken, string Scope);
