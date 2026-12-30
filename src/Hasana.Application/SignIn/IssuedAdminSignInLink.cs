namespace Hasana.Application.SignIn;

/// <summary>A one-time admin sign-in link issued on the server, with the workspace admin it signs in and when it expires unused.</summary>
/// <param name="IsMadeAdmin">Whether no active workspace admin was left and issuing the link made the person one.</param>
/// <param name="Path">The link's path on the install's address, such as /sign-in/link/abc.</param>
public sealed record IssuedAdminSignInLink(string Path, string Name, string Email, DateTimeOffset ExpiresAt, bool IsMadeAdmin = false)
{
    /// <summary>The whole link on the install at <paramref name="hasanaAddress" />, such as https://hasana.alnoor.example/sign-in/link/abc.</summary>
    public string AddressOn(Uri hasanaAddress) =>
        new Uri(new Uri(hasanaAddress.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/"), Path.TrimStart('/')).AbsoluteUri;
}
