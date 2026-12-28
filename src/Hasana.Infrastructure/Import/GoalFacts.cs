using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What Asana holds of a goal to make: its record, whom it is shared with, its Status updates and what is connected to it.</summary>
internal sealed record GoalFacts(JsonObject Record, AsanaShares Shares, IReadOnlyList<JsonObject> StatusUpdates)
{
    private const string PUBLIC = "public_to_workspace";

    private const string PARAGRAPH_BREAK = "\n\n";

    /// <summary>The Hasana status of each one Asana gives a goal's update, and of each a goal closes with there.</summary>
    public static readonly IReadOnlyDictionary<string, GoalStatus> STATUSES = new Dictionary<string, GoalStatus>
    {
        ["on_track"] = GoalStatus.OnTrack,
        ["at_risk"] = GoalStatus.AtRisk,
        ["off_track"] = GoalStatus.OffTrack,
        ["achieved"] = GoalStatus.Achieved,
        ["partial"] = GoalStatus.PartlyAchieved,
        ["missed"] = GoalStatus.Missed,
        ["dropped"] = GoalStatus.Dropped,
    };

    /// <summary>What is connected to the goal; null when Asana did not share it.</summary>
    public required AsanaGoalItems? Items { get; init; }

    /// <summary>The ids of the people its notes mention and the crawl lists, by the Asana ids of their users.</summary>
    public IReadOnlyDictionary<string, long> Mentioned { get; init; } = new Dictionary<string, long>();

    /// <summary>What the goal closed as; null for an open one.</summary>
    public GoalStatus? Result => STATUSES.TryGetValue(Record["status"].AsText() ?? string.Empty, out GoalStatus status) && !GoalStatusUpdate.IsOpen(status) ? status : null;

    public string Gid => Record.GidOf()!;

    /// <summary>Whether Asana gave the goal no team, though it is no company goal there.</summary>
    public bool IsTeamlessInAsana => !IsWorkspaceLevel(Record) && Record["team"].GidOf() is null;

    /// <summary>The goal's name, or its Asana id when it has none.</summary>
    public string Name => Record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : Gid;

    /// <summary>Public only when Asana says its whole workspace may see the goal.</summary>
    public ItemVisibility Visibility => Record["privacy_setting"].AsText() == PUBLIC ? ItemVisibility.Public : ItemVisibility.Private;

    public AsanaWriting Notes => AsanaWriting.NotesOf(Record);

    /// <summary>When its newest status update was posted; null for a goal with none.</summary>
    public DateTimeOffset? NewestUpdateAt => StatusUpdates.Max(update => update["created_at"].AsMoment());

    /// <summary>Whether the goal <paramref name="record" /> holds is one of the whole Asana workspace rather than of a team.</summary>
    public static bool IsWorkspaceLevel(JsonObject record) => record["is_workspace_level"].AsFlag() ?? false;

    /// <summary>
    ///     The goal's notes, cut where they would be too long, and under them a line for each custom field with a value, as Markdown, times being those of
    ///     <paramref name="calendar" />.
    /// </summary>
    public string DescriptionIn(WorkingCalendar calendar)
    {
        IEnumerable<string> lines = Record["custom_fields"].RecordsOf().Select(value => (Name: value["name"].AsText(), Text: value.FieldTextIn(calendar).NullIfBlank()))
            .Where(field => field.Text is not null).Select(field => $"{OnOneLine(field.Name)}: {OnOneLine(field.Text)}");
        string values = AsanaText.ToMarkdown(string.Join('\n', lines)).CutTo(TaskItem.MAX_DESCRIPTION_LENGTH);
        string notes = AsanaText.ToMarkdown(Notes, Mentioned);
        if (values.Length == 0)
            return notes.CutMarkdownTo(TaskItem.MAX_DESCRIPTION_LENGTH);

        string kept = notes.CutMarkdownTo(Math.Max(0, TaskItem.MAX_DESCRIPTION_LENGTH - PARAGRAPH_BREAK.Length - values.Length));
        return kept.Length == 0 ? values : kept + PARAGRAPH_BREAK + values;
    }

    /// <summary>The Goal period while goal years start in <paramref name="yearStartMonth" />, that of the goal year of <paramref name="undatedDay" /> when Asana gives no dates, and whether it was given so.</summary>
    public (GoalPeriod Period, bool IsGiven) PeriodOf(DateOnly undatedDay, int yearStartMonth) => AsanaGoalDates.Of(Record) is { } dates
        ? (dates.ToPeriod(yearStartMonth), false)
        : (GoalYear.Of(undatedDay, yearStartMonth).PeriodOf(GoalPeriodKind.Year, 1), true);

    private static string OnOneLine(string? text) => string.Join(' ', (text ?? string.Empty).ToLines()).AsPlainName();
}
