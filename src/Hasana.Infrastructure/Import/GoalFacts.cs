using System.Text.Json.Nodes;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What Asana holds of a goal to make: its record, who shares it, its owner aside, and its Status updates.</summary>
internal sealed record GoalFacts(JsonObject Record, IReadOnlyList<AsanaShare> Shares, IReadOnlyList<JsonObject> StatusUpdates)
{
    private const string PUBLIC = "public_to_workspace";

    private const string PARAGRAPH_BREAK = "\n\n";

    public string Gid => Record.GidOf()!;

    /// <summary>The goal's name, or its Asana id when it has none.</summary>
    public string Name => Record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : Gid;

    /// <summary>Public only when Asana says its whole workspace may see the goal.</summary>
    public ItemVisibility Visibility => Record["privacy_setting"].AsText() == PUBLIC ? ItemVisibility.Public : ItemVisibility.Private;

    /// <summary>The share of its owner; null for a goal with none.</summary>
    public AsanaShare? Owner => AsanaShare.OfOwner(Record);

    /// <summary>When its newest status update was posted; null for a goal with none.</summary>
    public DateTimeOffset? NewestUpdateAt => StatusUpdates.Max(update => update["created_at"].AsMoment());

    /// <summary>The goal's notes, cut where they would be too long, and under them a line for each custom field with a value, as Markdown.</summary>
    public string Description
    {
        get
        {
            IEnumerable<string> lines = Record["custom_fields"].RecordsOf().Where(value => value["display_value"].AsText().NullIfBlank() is not null)
                .Select(value => $"{OnOneLine(value["name"])}: {OnOneLine(value["display_value"])}");
            string values = AsanaText.ToMarkdown(string.Join('\n', lines)).CutTo(TaskItem.MAX_DESCRIPTION_LENGTH);
            string notes = AsanaText.ToMarkdown(Record["notes"].AsText());
            if (values.Length == 0)
                return notes.CutTo(TaskItem.MAX_DESCRIPTION_LENGTH);

            string kept = notes.CutTo(Math.Max(0, TaskItem.MAX_DESCRIPTION_LENGTH - PARAGRAPH_BREAK.Length - values.Length));
            return kept.Length == 0 ? values : kept + PARAGRAPH_BREAK + values;
        }
    }

    /// <summary>The Goal period while goal years start in <paramref name="yearStartMonth" />, that of the goal year of <paramref name="undatedDay" /> when Asana gives no dates, and whether it was given so.</summary>
    public (GoalPeriod Period, bool IsGiven) PeriodOf(DateOnly undatedDay, int yearStartMonth) => AsanaGoalDates.Of(Record) is { } dates
        ? (dates.ToPeriod(yearStartMonth), false)
        : (GoalYear.Of(undatedDay, yearStartMonth).PeriodOf(GoalPeriodKind.Year, 1), true);

    private static string OnOneLine(JsonNode? text) => string.Join(' ', (text.AsText() ?? string.Empty).ToLines()).AsPlainName();
}
