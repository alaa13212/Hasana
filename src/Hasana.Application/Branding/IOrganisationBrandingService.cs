using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Branding;

[RemoteService]
public interface IOrganisationBrandingService
{
    /// <summary>The organisation branding every visitor sees, signed in or not; its name is empty before setup.</summary>
    [AllowAnonymous]
    Task<OrganisationBranding> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves <paramref name="form" /> and lists each part it changes in the change list; refuses with
    ///     <see cref="Refusal.NotWorkspaceAdmin" /> unless the session's person is a workspace admin.
    /// </summary>
    Task ChangeAsync(BrandingForm form, CancellationToken cancellationToken);
}
