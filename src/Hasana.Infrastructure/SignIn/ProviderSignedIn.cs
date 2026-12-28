namespace Hasana.Infrastructure.SignIn;

/// <summary>The person with <paramref name="PersonId" /> signed in at <paramref name="Provider" /> as <paramref name="Identity" />.</summary>
internal sealed record ProviderSignedIn(long PersonId, OpenedProvider Provider, ProviderIdentity Identity);
