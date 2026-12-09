using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Setup;

[RemoteService]
public interface ISetupService
{
    /// <summary>
    ///     Records the organisation's first settings, creates the first workspace admin with a password account and
    ///     starts their session; refuses with <see cref="Refusal.AlreadySetUp" /> once the install is set up.
    /// </summary>
    [AllowAnonymous]
    Task SetUpAsync(SetupForm form, CancellationToken cancellationToken);
}
