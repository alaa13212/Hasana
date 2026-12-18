using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Views;

[RemoteService]
public interface ISavedViewService
{
    /// <summary>
    ///     The default of a page and whether the caller may save it. A condition of the default naming something that is gone, such as a
    ///     Custom field taken off the list, a removed Tag or section or a deactivated person, comes back unavailable and narrows nothing.
    ///     Refuses with <see cref="Refusal.InvalidSavedViewTarget" />, <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<PageDefault> GetDefaultAsync(SavedViewTarget target, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves what a page holds as its default in place of the one there, telling nobody. A project's is saved by whoever may change it
    ///     and a team's Intake by those who triage it, others refused with <see cref="Refusal.SavedDefaultNotAllowed" />; My Tasks and
    ///     Inbox are the caller's own. Refuses as <see cref="GetDefaultAsync" /> does, or with <see cref="Refusal.InvalidSavedViewSettings" /> or <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task SaveDefaultAsync(SaveDefaultForm form, CancellationToken cancellationToken);
}
