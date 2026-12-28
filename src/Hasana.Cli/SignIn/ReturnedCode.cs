namespace Hasana.Cli.SignIn;

/// <summary>An authorization code with what proves that the CLI asked for it: the address it came back to and the PKCE verifier.</summary>
internal sealed record ReturnedCode(string Code, string ReturnAddress, string Verifier);
