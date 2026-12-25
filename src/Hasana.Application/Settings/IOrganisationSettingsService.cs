using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Settings;

[RemoteService]
public interface IOrganisationSettingsService
{
    /// <summary>The organisation settings new work follows now, for any signed-in person.</summary>
    Task<OrganisationSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Applies <paramref name="form" /> and lists each setting it changes in the change list; refuses with
    ///     <see cref="Refusal.NotWorkspaceAdmin" /> unless the session's person is a workspace admin.
    /// </summary>
    Task ChangeAsync(OrganisationSettingsForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     How many Forms that take answers are open to anyone, and so are Public forms once <see cref="OrganisationSettings.CanOpenFormsToAnyone" /> is on;
    ///     refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless the session's person is a workspace admin.
    /// </summary>
    Task<int> CountFormsOpenToAnyoneAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Every organisation setting change, newest first; refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless
    ///     the session's person is a workspace admin.
    /// </summary>
    Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken);
}
