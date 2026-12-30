using Hasana.Application.Refusals;

namespace Hasana.Application.SignIn;

/// <summary>One-time admin sign-in links, for an install whose sign-in provider has failed; on the server only.</summary>
public interface IAdminSignInLinkService
{
    /// <summary>
    ///     Issues a link that signs in the active workspace admin with <paramref name="email" />, or the first of them
    ///     when it is null; null when none matches. When no active workspace admin is left, makes the active person with
    ///     <paramref name="email" /> one and lists that in the change list.
    /// </summary>
    Task<IssuedAdminSignInLink?> IssueAsync(string? email, CancellationToken cancellationToken);

    /// <summary>
    ///     Uses the link with <paramref name="token" /> and starts a session for its workspace admin; refuses with
    ///     <see cref="Refusal.InvalidAdminSignInLink" /> when it is unknown, used, removed, expired or its person is no longer an active admin.
    /// </summary>
    Task SignInAsync(string token, CancellationToken cancellationToken);
}
