namespace Hasana.Application.Agents;

/// <summary>The tokens a connection holds from now on.</summary>
public sealed record IssuedTokens(string AccessToken, TimeSpan AccessLifetime, string RefreshToken, string Scope);
