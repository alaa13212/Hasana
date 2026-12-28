namespace Hasana.Infrastructure.SignIn;

/// <summary>The job that fetches the picture the sign-in provider has of the person with <paramref name="PersonId" />.</summary>
/// <param name="Address">Where the picture is; null when only <paramref name="UserInfo" /> can say.</param>
/// <param name="UserInfo">Where the provider's user info is read, its access token sealed; null when <paramref name="Address" /> is known.</param>
internal sealed record KeepProviderPicture(long PersonId, string? Address, ProviderUserInfo? UserInfo);
