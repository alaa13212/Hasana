using System.Globalization;
using System.Text.RegularExpressions;

namespace Hasana.Server.Client.Offline;

/// <summary>The projects and tasks that written texts mention by name.</summary>
internal static partial class MentionedItems
{
    private const string PROJECT = "project";
    private const string TASK = "task";

    /// <summary>The ids of the tasks mentioned in <paramref name="texts" />, the HTML of written texts.</summary>
    public static IEnumerable<long?> TaskIdsIn(IReadOnlyCollection<string?> texts) => IdsIn(texts, TASK);

    /// <summary>The ids of the projects mentioned in <paramref name="texts" />, and of those whose page shows a task mentioned there.</summary>
    public static IEnumerable<long?> ProjectIdsIn(IReadOnlyCollection<string?> texts) => IdsIn(texts, PROJECT);

    private static IEnumerable<long?> IdsIn(IReadOnlyCollection<string?> texts, string part) =>
        texts.OfType<string>().SelectMany(text => Mention().Matches(text)).Where(mention => mention.Groups[part].Success)
            .Select(mention => long.TryParse(mention.Groups[part].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : (long?)null);

    [GeneratedRegex($"""<(?:a href="/projects/(?<{PROJECT}>[0-9]+)(?:[?][^"]*)?"|span) class="mention" data-kind="[a-z]+" dir="auto">(?:#(?<{TASK}>[0-9]+) )?""", RegexOptions.CultureInvariant)]
    private static partial Regex Mention();
}
