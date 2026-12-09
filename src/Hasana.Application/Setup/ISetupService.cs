using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Setup;

[RemoteService]
public interface ISetupService
{
    /// <summary>
    ///     Records the organisation's first settings, connects the sign-in provider when asked, creates the first
    ///     workspace admin with a password account or on the provider, and starts their session; refuses with
    ///     <see cref="Refusal.AlreadySetUp" /> once the install is set up.
    /// </summary>
    [AllowAnonymous]
    Task<SetupOutcome> SetUpAsync(SetupForm form, CancellationToken cancellationToken);
}
