namespace Hasana.Application.SignIn;

/// <summary>One-time admin sign-in links, for an install whose sign-in provider has failed; on the server only.</summary>
public interface IAdminSignInLinkService
{
    /// <summary>
    ///     Issues a link that signs in the workspace admin with <paramref name="email" />, or the first workspace admin
    ///     when it is null; throws <see cref="InvalidOperationException" /> when no workspace admin matches.
    /// </summary>
    Task<IssuedAdminSignInLink> IssueAsync(string? email, CancellationToken cancellationToken);
}
