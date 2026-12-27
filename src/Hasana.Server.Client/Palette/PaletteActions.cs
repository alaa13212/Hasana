using Hasana.Application.Projects;
using Hasana.Application.Refusals;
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
    /// <summary>How many entries hold the place of the actions on a task or a Selection while it is read.</summary>
    private const int AWAITED_COUNT = 3;

    /// <summary>How many entries hold the place of the actions that a row does not tell of while its task is read.</summary>
    private const int UNTOLD_COUNT = 5;

    public IReadOnlyList<PaletteGroup> ListActs() => [List(PaletteTarget.Of(shortcuts)), .. ProjectGroups()];

    public async Task<IReadOnlyList<PaletteGroup>> ReadActsAsync(long personId) =>
        [await ReadAsync(PaletteTarget.Of(shortcuts), personId), .. ProjectGroups()];

    public PaletteGroup ListActsOn(IMenuRows rows) => List(PaletteTarget.On(rows, shortcuts.OpenTask));

    public Task<PaletteGroup> ReadActsOnAsync(IMenuRows rows, long? personId) => ReadAsync(PaletteTarget.On(rows, shortcuts.OpenTask), personId);

    public async Task<IReadOnlyList<PaletteEntry>> ReadCreatesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TeamSummary> all = (await teams.GetTeamsAsync(cancellationToken)).ListInUse();
        List<PaletteEntry> entries = [];
        if (all.Any(team => team.Rights.Has(TeamRight.WorkOnProjects)))
        {
            entries.Add(PaletteEntry.OfWords(localizer, "CreateTask") with { Icon = IconName.Check, Shortcut = Shortcut.CreateTask, ActAsync = page.BeginTaskAsync });
            entries.Add(PaletteEntry.OfWords(localizer, "CreateProject") with { Icon = IconName.Projects, Href = DialogByAddress.PathOf(ProjectsPage.ROUTE) });
        }

        if (all.Any(team => team.Rights.Has(TeamRight.Lead)))
            entries.Add(PaletteEntry.OfWords(localizer, "CreatePortfolio") with { Icon = IconName.Portfolio, Href = DialogByAddress.PathOf(PortfoliosPage.ROUTE) });

        return entries;
    }

    /// <summary>What is known at once of the actions on <paramref name="target" />, with those of its tasks awaited while they are still to be read.</summary>
    private PaletteGroup List(PaletteTarget target)
    {
        if (target.Selected is { } selected)
            return GroupOf(selected, []) with { AwaitedCount = AWAITED_COUNT };

        if (target.TaskId is null || target.Open?.Standing is not null)
            return GroupOf(target, target.Open?.Standing);

        if (target.Told is { } told)
            return GroupOf(target, TaskStanding.Of(told)) with { AwaitedCount = UNTOLD_COUNT };

        List<PaletteEntry> own = [.. OwnEntriesOf(target), .. FixedEntriesOf(target)];
        return new PaletteGroup(own.Count > 0 ? "PaletteItemActions" : "TaskPane", own) { ItemName = target.IsInRowMenu ? target.Row?.Name : null, AwaitedCount = AWAITED_COUNT };
    }

    private async Task<PaletteGroup> ReadAsync(PaletteTarget target, long? personId)
    {
        if (target.Selected is { } selected)
            return GroupOf(selected, await selected.ReadOptionsAsync());

        try
        {
            return GroupOf(target, target.TaskId is { } taskId ? target.Open?.Standing ?? await tasks.ReadStandingAsync(taskId, personId) : null);
        }
        catch (RefusedException)
        {
            return GroupOf(target, null);
        }
    }

    /// <summary>The actions on <paramref name="target" />, whose task stands as <paramref name="standing" /> says; <paramref name="standing" /> is null when there is no task the person may read.</summary>
    private PaletteGroup GroupOf(PaletteTarget target, TaskStanding? standing)
    {
        IEnumerable<PaletteEntry> own = OwnEntriesOf(target);
        return standing is null
            ? new PaletteGroup("PaletteItemActions", own.ToList())
            : new PaletteGroup("PaletteTaskActions", [.. own, .. TaskEntriesOf(target, standing)]) { ItemName = standing.Task.Name };
    }

    private PaletteGroup GroupOf(ISelectedRows selected, IReadOnlyList<SelectionOption> options) =>
        new(selected.CountKey, options.Select(option => EntryOf(option.NameKey, option.Shortcut) with { Icon = option.Icon, ActAsync = option.ActAsync }).ToList()) { Count = selected.Count };

    private IEnumerable<PaletteGroup> ProjectGroups() =>
        page.Project is { Detail: { } detail } project ? [new PaletteGroup("PaletteProjectActions", EntriesOf(project, detail).ToList()) { ItemName = detail.Name }] : [];

    /// <summary>The actions that the task allows; in the menu of a row first those the row tells of, which so keep their places once the task is read.</summary>
    private IEnumerable<PaletteEntry> TaskEntriesOf(PaletteTarget target, TaskStanding standing)
    {
        ILookup<bool, PaletteEntry> entries = TaskAction.ALL.Where(action => action.IsAllowed(standing) && (target.Open is not null || !action.IsForOpenTaskOnly))
            .ToLookup(target.IsKnown,
                action => EntryOf(action.NameKeyOf(standing), action.Shortcut) with { Icon = action.Icon, ActAsync = () => target.ActAsync(action.NamedFor(standing), standing) });
        IEnumerable<PaletteEntry> tab = TabEntriesOf(target, standing);
        return [.. entries[true], .. tab, .. entries[false]];
    }

    /// <summary>The actions that every task allows, in the menu of a row that tells nothing else of its task.</summary>
    private IEnumerable<PaletteEntry> FixedEntriesOf(PaletteTarget target) =>
        TaskAction.ALL.Where(target.IsKnown).Select(action => EntryOf(action.FixedNameKey!, action.Shortcut) with { Icon = action.Icon, ActAsync = () => target.ActAsync(action, null) });

    private IEnumerable<PaletteEntry> TabEntriesOf(PaletteTarget target, TaskStanding standing) =>
        target.IsInRowMenu ? [EntryOf("OpenInNewTab", null) with { Icon = IconName.ExternalLink, Href = ProjectLink.TaskPathOf(standing.Task.ProjectId, standing.Task.Id) }] : [];

    /// <summary>The actions of the highlighted row itself, such as archiving an item of the Inbox.</summary>
    private IEnumerable<PaletteEntry> OwnEntriesOf(PaletteTarget target) =>
        target is not { Rows: { } rows, Row: { } row }
            ? []
            : row.Actions.Where(action => action.IsAllowed)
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
