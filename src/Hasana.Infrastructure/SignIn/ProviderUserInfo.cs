namespace Hasana.Infrastructure.SignIn;

/// <summary>Where the sign-in provider says more of the account <paramref name="Subject" />, and the access token that lets Hasana read it, sealed while it waits in a job.</summary>
internal sealed record ProviderUserInfo(string Endpoint, string Subject, string AccessToken);
