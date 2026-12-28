namespace Hasana.Cli.SignIn;

/// <summary>The CLI as a client registered with the Hasana at an address.</summary>
internal sealed record OAuthClient(string Address, string ClientId);
