namespace Hasana.Cli.SignIn;

/// <summary>The tokens Hasana gives, as its token endpoint answers them.</summary>
internal sealed record TokenAnswer(string AccessToken, int ExpiresIn, string RefreshToken, string Scope);
