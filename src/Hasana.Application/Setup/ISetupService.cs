using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Setup;

[RemoteService]
public interface ISetupService
{
    /// <summary>
    ///     Records the organisation's first settings, connects the sign-in provider when asked, and creates the first
    ///     workspace admin: with a password account and a session started, or on the provider and signed out until they
    ///     sign in through it; refuses with <see cref="Refusal.AlreadySetUp" /> once the install is set up.
    /// </summary>
    [AllowAnonymous]
    Task<SetupOutcome> SetUpAsync(SetupForm form, CancellationToken cancellationToken);
}
