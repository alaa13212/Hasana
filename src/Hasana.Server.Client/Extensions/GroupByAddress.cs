using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Views;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;

namespace Hasana.Server.Client.Extensions;

/// <summary>How an address writes what a project's tasks are grouped by, in its <see cref="ProjectLink.GROUP_BY_QUERY" /> value, or a portfolio's items: a word, or the id of a field.</summary>
public static class GroupByAddress
{
    /// <summary>The grouping <paramref name="text" /> names; no grouping for none and for anything unknown.</summary>
    public static TaskGrouping Read(string? text)
    {
        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long fieldId))
            return TaskGrouping.ByField(fieldId);

        return TaskGrouping.Of(EnumParser.ReadDefined<TaskGroupBy>(text) ?? TaskGroupBy.None, null);
    }

    /// <summary>The value for <paramref name="grouping" />; null for no grouping.</summary>
    public static string? Write(TaskGrouping grouping) => grouping.By == TaskGroupBy.None ? null : grouping.FieldId?.ToInvariantString() ?? grouping.By.ToString();

    /// <summary>The value for a page that shows <paramref name="shown" /> and goes by <paramref name="held" />, which names no grouping too where the view holds one.</summary>
    public static string? Write(SavedViewSettings shown, SavedViewSettings held) => Write(shown.Grouping) ?? (held.Grouping == TaskGrouping.NONE ? null : ProjectLink.NO_GROUP);
}
