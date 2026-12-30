using Hasana.Application.Refusals;
using Hasana.Domain.Organisations;
using Hasana.RemoteService;

namespace Hasana.Application.Settings;

[RemoteService]
public interface IOrganisationSettingsService
{
    /// <summary>The organisation settings new work follows now, for any signed-in person.</summary>
    Task<OrganisationSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Applies what <paramref name="form" /> changes of the settings the admin read and lists each in the change list; refuses with <see cref="Refusal.NotWorkspaceAdmin" />, with <see cref="Refusal.IncompleteSettingsBefore" /> when
    ///     the form lacks some of the settings read, with <see cref="Refusal.OrganisationSettingChangedMeanwhile" /> when someone else changed one of those it changes since, and with
    ///     <see cref="Refusal.OwnAuthenticatorCodeMissing" /> when it turns required codes on and the admin has a password account without one.
    /// </summary>
    Task ChangeAsync(OrganisationSettingsForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     How many Forms that take answers are open to anyone, and so are Public forms once <see cref="OrganisationSettingValues.CanOpenFormsToAnyone" /> is on;
    ///     refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless the session's person is a workspace admin.
    /// </summary>
    Task<int> CountFormsOpenToAnyoneAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Who has no authenticator code yet; refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless the session's person is a workspace admin.
    /// </summary>
    Task<MissingAuthenticatorCodes> GetMissingAuthenticatorCodesAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Every organisation setting change, newest first; refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless
    ///     the session's person is a workspace admin.
    /// </summary>
    Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken);
}
