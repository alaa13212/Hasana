using Hasana.Application.Refusals;
using Hasana.Domain.HomePages;
using Hasana.RemoteService;

namespace Hasana.Application.HomePages;

/// <summary>The Widgets on the caller's own Home page.</summary>
[RemoteService]
public interface IHomePageService
{
    /// <summary>The caller's Widgets in order: every Widget a Home page starts with while they never changed theirs.</summary>
    Task<WidgetArrangement> GetArrangementAsync(CancellationToken cancellationToken);

    /// <summary>Moves a Widget before another one, or last. Refuses with <see cref="Refusal.UnknownWidget" /> or <see cref="Refusal.WidgetNotOnHomePage" />.</summary>
    Task MoveWidgetAsync(MoveWidgetForm form, CancellationToken cancellationToken);

    /// <summary>Sets a Widget to half or full width. Refuses with <see cref="Refusal.UnknownWidget" /> or <see cref="Refusal.WidgetNotOnHomePage" />.</summary>
    Task SizeWidgetAsync(SizeWidgetForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Ticks teams in a Widget about teams, beside those ticked already. For a person in no team, the first pick in a Widget with none ticked also ticks them in the
    ///     others with none. Refuses with <see cref="Refusal.UnknownWidget" />, for a Widget that is not about teams too, <see cref="Refusal.WidgetNotOnHomePage" /> or
    ///     <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task TickTeamsAsync(WidgetTeamsForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Unticks a team in a Widget about teams, which follows the caller's own once none is ticked; nothing happens when it was not ticked. Refuses with
    ///     <see cref="Refusal.UnknownWidget" />, for a Widget that is not about teams too, or <see cref="Refusal.WidgetNotOnHomePage" />.
    /// </summary>
    Task UntickTeamAsync(WidgetTeamForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Unticks every team in a Widget about teams, which then follows the caller's own. Refuses with <see cref="Refusal.UnknownWidget" />, for a Widget that is not
    ///     about teams too, or <see cref="Refusal.WidgetNotOnHomePage" />.
    /// </summary>
    Task FollowOwnTeamsAsync(WidgetForm form, CancellationToken cancellationToken);

    /// <summary>Adds a Widget last, at half width; nothing happens when it is there. Refuses with <see cref="Refusal.UnknownWidget" />.</summary>
    Task AddWidgetAsync(WidgetForm form, CancellationToken cancellationToken);

    /// <summary>Removes a Widget and returns the arrangement that held it. Refuses with <see cref="Refusal.UnknownWidget" /> or <see cref="Refusal.WidgetNotOnHomePage" />.</summary>
    Task<WidgetArrangement> RemoveWidgetAsync(WidgetForm form, CancellationToken cancellationToken);

    /// <summary>Undoes removing a Widget: puts it back where it was, as it was. Refuses with <see cref="Refusal.UnknownWidget" />.</summary>
    Task PutWidgetBackAsync(PutWidgetBackForm form, CancellationToken cancellationToken);

    /// <summary>Returns the caller's Home page to how every one begins, and returns the arrangement it had.</summary>
    Task<WidgetArrangement> ResetAsync(CancellationToken cancellationToken);

    /// <summary>Undoes a reset. Refuses with <see cref="Refusal.UnknownWidget" />, or with <see cref="Refusal.HomePageChangedSince" /> when a Widget was changed after it.</summary>
    Task UndoResetAsync(UndoHomePageResetForm form, CancellationToken cancellationToken);
}
