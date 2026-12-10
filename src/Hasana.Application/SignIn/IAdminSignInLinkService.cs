using Hasana.Application.Refusals;

namespace Hasana.Application.SignIn;

/// <summary>One-time admin sign-in links, for an install whose sign-in provider has failed; on the server only.</summary>
public interface IAdminSignInLinkService
{
    /// <summary>
    ///     Issues a link that signs in the workspace admin with <paramref name="email" />, or the first workspace admin
    ///     when it is null; throws <see cref="InvalidOperationException" /> when no workspace admin matches.
    /// </summary>
    Task<IssuedAdminSignInLink> IssueAsync(string? email, CancellationToken cancellationToken);

    /// <summary>
    ///     Uses the link with <paramref name="token" /> and starts a session for its workspace admin; refuses with
    ///     <see cref="Refusal.InvalidAdminSignInLink" /> when it is unknown, used, expired or its person is no longer an admin.
    /// </summary>
    Task SignInAsync(string token, CancellationToken cancellationToken);
}
