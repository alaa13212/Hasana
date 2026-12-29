using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Views;

[RemoteService]
public interface ISavedViewService
{
    /// <summary>
    ///     The default of a page and whether the caller may save it. A condition of the default naming something that is gone, such as a
    ///     Custom field taken off the list, a removed Tag or section or a deactivated person, or that the caller may not read, comes back unavailable and narrows nothing.
    ///     Refuses with <see cref="Refusal.InvalidSavedViewTarget" />, <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<PageDefault> GetDefaultAsync(SavedViewTarget target, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves what a page holds as its default in place of the one there, telling nobody. A default that a person named stays as a view, and a new one is made. A project's is saved by whoever may change it
    ///     and a team's Intake by those who triage it, others refused with <see cref="Refusal.SavedDefaultNotAllowed" />; My Tasks and
    ///     Inbox are the caller's own. Refuses as <see cref="GetDefaultAsync" /> does, or with <see cref="Refusal.InvalidSavedViewSettings" /> or <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task SaveDefaultAsync(SaveDefaultForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The named views of a page, the default first and then the rest by name, and whether the caller may change them. A project's or an
    ///     Intake's are shared by its readers; My Tasks' are the caller's own, which nobody else sees.
    ///     Refuses with <see cref="Refusal.InvalidSavedViewTarget" /> for the Inbox, which has none, and as <see cref="GetDefaultAsync" /> does.
    /// </summary>
    Task<PageViews> GetViewsAsync(SavedViewTarget target, CancellationToken cancellationToken);

    /// <summary>The latest version of a named view, its unavailable conditions marked; none once it is gone or when it is not of the page. Refuses as <see cref="GetViewsAsync" /> does.</summary>
    Task<FoundView> GetViewAsync(ViewReference reference, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a named view of what a page holds, telling nobody, and returns its id. Whoever may save the page's default may; others are refused
    ///     with <see cref="Refusal.SavedDefaultNotAllowed" />. Refuses with <see cref="Refusal.InvalidViewName" /> or <see cref="Refusal.ViewNameTaken" />
    ///     (a name another view of the page has, letter case ignored), and as <see cref="SaveDefaultAsync" /> does.
    /// </summary>
    Task<long> CreateViewAsync(NewViewForm form, CancellationToken cancellationToken);

    /// <summary>Replaces what a named view holds with what a page holds now. Refuses with <see cref="Refusal.UnknownNamedView" /> and as <see cref="CreateViewAsync" /> does.</summary>
    Task ChangeViewAsync(ChangeViewForm form, CancellationToken cancellationToken);

    /// <summary>Renames a named view. Refuses as <see cref="CreateViewAsync" /> does, and with <see cref="Refusal.UnknownNamedView" />.</summary>
    Task RenameViewAsync(RenameViewForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a named view, the default too, after which the page has no default. Refuses as <see cref="ChangeViewAsync" /> does.</summary>
    Task DeleteViewAsync(ViewReference reference, CancellationToken cancellationToken);

    /// <summary>Makes a named view the page's default in place of the one there, which stays as a view. Refuses as <see cref="ChangeViewAsync" /> does.</summary>
    Task SetDefaultViewAsync(ViewReference reference, CancellationToken cancellationToken);
}
