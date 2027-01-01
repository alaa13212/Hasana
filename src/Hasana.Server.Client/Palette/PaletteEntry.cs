using System.Globalization;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Palette;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Palette;

/// <summary>One line of the Command palette and what picking it does.</summary>
public sealed record PaletteEntry
{
    /// <summary>The key of the entry that creates a task.</summary>
    public const string CREATE_TASK_KEY = "CreateTask";

    /// <summary>The key of the entry that creates a portfolio.</summary>
    public const string CREATE_PORTFOLIO_KEY = "CreatePortfolio";

    /// <summary>What tells the entry of all the results from the others.</summary>
    public const string RESULTS_KEY = "search";

    private const string INTAKE_KEY = "IntakeOf";
    private const string APPEARANCE_KEY = "Appearance";
    private const string THEME_KEY = "Theme";

    /// <summary>What tells the entry from the others.</summary>
    public required string Key { get; init; }

    public required RenderFragment Label { get; init; }

    /// <summary>What <see cref="Label" /> says when it is a name alone; null when other words stand around one.</summary>
    public string? Name { get; init; }

    /// <summary>The names typed words find the entry by.</summary>
    public IReadOnlyList<string> Names { get; init; } = [];

    /// <summary>Words of the interface that tell the entry from others of its name; null for none.</summary>
    public string? Note { get; init; }

    public IconName Icon { get; init; }

    /// <summary>The item the entry opens; null for a page or an action.</summary>
    public PaletteItem? Item { get; init; }

    /// <summary>Whether the entry opens a page everyone has or a place in the settings.</summary>
    public bool IsPage { get; init; }

    /// <summary>The Shortcut that does the same; null for none.</summary>
    public Shortcut? Shortcut { get; init; }

    /// <summary>What the action is about, between whose groups the menu of a row draws a line.</summary>
    public ActGroup Group { get; init; }

    /// <summary>The address the entry opens; null for an action.</summary>
    public string? Href { get; init; }

    /// <summary>What an entry with no address does.</summary>
    public Func<Task> ActAsync { get; init; } = () => Task.CompletedTask;

    /// <summary>The page <paramref name="place" />.</summary>
    public static PaletteEntry OfPage(IStringLocalizer<Strings> localizer, MenuPlace place) =>
        OfWords(localizer, place.NameKey) with { Icon = place.Icon, Href = place.Href, IsPage = true, Shortcut = place.Shortcut };

    /// <summary>What the words of <paramref name="key" /> name.</summary>
    public static PaletteEntry OfWords(IStringLocalizer<Strings> localizer, string key)
    {
        string name = localizer[key];
        return new PaletteEntry { Key = key, Label = builder => builder.AddContent(0, name), Name = name, Names = [name, EnglishStrings.Of(key)] };
    }

    /// <summary>Showing Hasana in <paramref name="appearance" />, found by the name of that setting too.</summary>
    public static PaletteEntry OfAppearance(IStringLocalizer<Strings> localizer, Appearance appearance)
    {
        PaletteEntry entry = OfWords(localizer, THEME_KEY + appearance);
        return entry with { Icon = IconName.Appearance, Names = [.. entry.Names, localizer[APPEARANCE_KEY], EnglishStrings.Of(APPEARANCE_KEY)] };
    }

    /// <summary>A view of the Inbox, found by the Inbox's name too.</summary>
    public static PaletteEntry OfInboxView(IStringLocalizer<Strings> localizer, InboxView view)
    {
        PaletteEntry entry = OfWords(localizer, EnumStringExtensions.KeyOf(view));
        string inbox = localizer["Inbox"];
        return entry with
        {
            Icon = IconName.Inbox,
            Href = InboxLink.PathOf(view),
            IsPage = true,
            Note = inbox,
            Names = [.. entry.Names, $"{inbox} {entry.Names[0]}", $"{EnglishStrings.Of("Inbox")} {entry.Names[1]}"],
        };
    }

    /// <summary>The item <paramref name="item" />.</summary>
    public static PaletteEntry OfItem(IStringLocalizer<Strings> localizer, PaletteItem item)
    {
        bool isIntake = item.Kind == PaletteKind.Intake;
        return new PaletteEntry
        {
            Key = $"{item.Kind}-{item.Id.ToInvariantString()}",
            Label = isIntake ? localizer.WithUserText(INTAKE_KEY, item.Name) : UserTextOf(item.Name),
            Name = isIntake ? null : item.Name,
            Names = isIntake ? [item.Name, localizer[INTAKE_KEY, item.Name.Isolated()], string.Format(CultureInfo.InvariantCulture, EnglishStrings.Of(INTAKE_KEY), item.Name.Isolated())] : [item.Name],
            Note = NoteKeyOf(item) is { } note ? localizer[note].Value : null,
            Icon = IconOf(item.Kind),
            Item = item,
            Href = HrefOf(item),
        };
    }

    /// <summary>All the results for <paramref name="text" /> on the search page.</summary>
    public static PaletteEntry OfResults(IStringLocalizer<Strings> localizer, string text) => new()
    {
        Key = RESULTS_KEY,
        Label = localizer.WithUserText("SearchSeeAllFor", text),
        Icon = IconName.Search,
        Href = SearchAddress.Write(SearchQuery.ByWords(text)),
    };

    /// <summary>The results within one place alone, on the search page.</summary>
    public static PaletteEntry OfResults(IStringLocalizer<Strings> localizer, PaletteResults results) => new()
    {
        Key = "search-place",
        Label = localizer.WithUserText($"PaletteResultsIn{results.Place.Scope.Kind}", results.Place.Name),
        Icon = IconName.Search,
        Href = SearchAddress.Write(SearchQuery.ByWords(results.Text).In(results.Place.Scope)),
    };

    private static RenderFragment UserTextOf(string name) => builder =>
    {
        builder.OpenComponent<UserText>(0);
        builder.AddComponentParameter(1, nameof(UserText.Text), name);
        builder.CloseComponent();
    };

    /// <summary>The key of the words that tell <paramref name="item" /> from others of its name; null for none.</summary>
    private static string? NoteKeyOf(PaletteItem item) => item switch
    {
        { IsClosed: true, Kind: PaletteKind.Project } => "Archived",
        { IsClosed: true, Kind: PaletteKind.Goal } => "PaletteGoalClosed",
        { IsClosed: true } => "MentionClosed",
        { Kind: PaletteKind.Goal, Place: null } => "OrganisationGoal",
        _ => null,
    };

    private static IconName IconOf(PaletteKind kind) => kind switch
    {
        PaletteKind.Intake => IconName.Inbox,
        PaletteKind.Project => IconName.Projects,
        PaletteKind.Team => IconName.Teams,
        PaletteKind.Person => IconName.Person,
        PaletteKind.Task => IconName.Check,
        PaletteKind.Portfolio => IconName.Portfolio,
        PaletteKind.Goal => IconName.Goal,
        PaletteKind.Form => IconName.File,
        PaletteKind.SavedSearch => IconName.Search,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string HrefOf(PaletteItem item) => item.Kind switch
    {
        PaletteKind.Intake => IntakeLink.PathOf(item.Id),
        PaletteKind.Project => ProjectLink.PathOf(item.Id),
        PaletteKind.Team => TeamLink.PathOf(item.Id),
        PaletteKind.Person => PersonLink.PathOf(item.Id),
        PaletteKind.Task => item.ProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, item.Id) : MyTasksPage.PathOf(item.Id),
        PaletteKind.Portfolio => PortfolioLink.PathOf(item.Id),
        PaletteKind.Goal => GoalLink.PathOf(item.Id),
        PaletteKind.Form => FormLink.PathOf(item.LinkKey!.Value),
        PaletteKind.SavedSearch => SearchAddress.WriteSaved(item.LinkKey!.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(item), item.Kind, null),
    };
}
