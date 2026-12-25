using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Palette;

/// <summary><see cref="IPaletteActions" /> from what Shortcuts act on and the page on the screen.</summary>
internal sealed class PaletteActions(IShortcuts shortcuts, IPageInView page, ITaskService tasks, ITeamService teams, IStringLocalizer<Strings> localizer) : IPaletteActions
{
    public async Task<IReadOnlyList<PaletteGroup>> ReadActsAsync(long personId)
    {
        List<PaletteGroup> groups = [];
        if (await ReadTaskGroupAsync(personId) is { } onTask)
            groups.Add(onTask);
        if (page.Project is { Detail: { } detail } project)
            groups.Add(new PaletteGroup("PaletteProjectActions", EntriesOf(project, detail).ToList()) { ItemName = detail.Name });

        return groups;
    }

    public async Task<IReadOnlyList<PaletteEntry>> ReadCreatesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TeamSummary> all = (await teams.GetTeamsAsync(cancellationToken)).Teams;
        List<PaletteEntry> entries = [];
        if (all.Any(team => team.Rights.Has(TeamRight.WorkOnProjects)))
        {
            entries.Add(PaletteEntry.OfWords(localizer, "CreateTask") with { Icon = IconName.Check, ActAsync = page.BeginTaskAsync });
            entries.Add(PaletteEntry.OfWords(localizer, "CreateProject") with { Icon = IconName.Projects, Href = DialogByAddress.PathOf(ProjectsPage.ROUTE) });
        }

        if (all.Any(team => team.Rights.Has(TeamRight.Lead)))
            entries.Add(PaletteEntry.OfWords(localizer, "CreatePortfolio") with { Icon = IconName.Portfolio, Href = DialogByAddress.PathOf(PortfoliosPage.ROUTE) });

        return entries;
    }

    /// <summary>The actions on the task in the pane, else on the row highlighted; null while there is neither.</summary>
    private async Task<PaletteGroup?> ReadTaskGroupAsync(long personId)
    {
        IShortcutTask? open = shortcuts.OpenTask;
        IShortcutRows? rows = shortcuts.Rows;
        ShortcutTarget? row = rows?.Current;
        IEnumerable<PaletteEntry> own = rows is null || row is null || (open is not null && row.TaskId != open.TaskId) ? [] : OwnEntriesOf(rows, row);
        if ((open?.TaskId ?? row?.TaskId) is not { } taskId)
            return new PaletteGroup("PaletteItemActions", own.ToList());

        TaskStanding standing = open?.Standing ?? await tasks.ReadStandingAsync(taskId, personId);
        IEnumerable<PaletteEntry> onTask = TaskAction.ALL.Where(action => action.IsAllowed(standing) && (open is not null || !action.IsForOpenTaskOnly))
            .Select(action => EntryOf(action.NameKeyOf(standing), action.Shortcut) with { Icon = action.Icon, ActAsync = () => open is not null ? open.ActAsync(action) : rows!.ActAsync(action) });
        return new PaletteGroup("PaletteTaskActions", [.. own, .. onTask]) { ItemName = standing.Task.Name };
    }

    /// <summary>The actions of <paramref name="row" /> itself, such as archiving an item of the Inbox.</summary>
    private IEnumerable<PaletteEntry> OwnEntriesOf(IShortcutRows rows, ShortcutTarget row) =>
        row.Actions.Where(action => action.IsAllowed)
            .Select(action => EntryOf(EnumStringExtensions.KeyOf(action.Shortcut), action.Shortcut) with { Icon = IconOf(action.Shortcut), ActAsync = () => rows.ActAsync(action.Shortcut) });

    private IEnumerable<PaletteEntry> EntriesOf(IOpenProject project, ProjectDetail detail)
    {
        if (detail is { Kind: ProjectKind.Delivery, CanEdit: true })
            yield return EntryOf("NewStatusUpdate", null) with { Icon = IconName.Pencil, Href = ProjectLink.NewStatusUpdatePathOf(detail.Id) };

        yield return EntryOf("ProjectSettings", null) with { Icon = IconName.Settings, Href = ProjectLink.SettingsPathOf(detail.Id) };
        yield return EntryOf(detail.IsPinned ? "Unpin" : "Pin", null) with { Icon = IconName.Pin, ActAsync = () => project.PinAsync(!detail.IsPinned) };
        foreach (ProjectTab tab in project.Tabs.Where(tab => !tab.IsSelected))
            yield return EntryOf(tab.NameKey, null) with { Icon = tab.Icon, Href = tab.Href, Note = localizer["PaletteTab"] };
    }

    /// <summary>The action the words of <paramref name="key" /> name, found by the name of <paramref name="shortcut" /> too.</summary>
    private PaletteEntry EntryOf(string key, Shortcut? shortcut)
    {
        PaletteEntry entry = PaletteEntry.OfWords(localizer, key);
        IReadOnlyList<string> known = shortcut is { } named ? [localizer.Name(named), EnglishStrings.Of(EnumStringExtensions.KeyOf(named))] : [];
        return entry with { Key = $"act-{key}", Names = [.. entry.Names, .. known], Shortcut = shortcut };
    }

    private static IconName IconOf(Shortcut shortcut) => shortcut switch
    {
        Shortcut.SnoozeItem => IconName.Clock,
        Shortcut.RestoreItem => IconName.ArrowBackUp,
        _ => IconName.Archive,
    };
}
