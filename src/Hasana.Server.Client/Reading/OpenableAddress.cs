using System.Collections.Specialized;
using System.Globalization;
using System.Web;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;

namespace Hasana.Server.Client.Reading;

/// <summary>An address of this site a person may open next: its <paramref name="Path" />, such as <c>/projects/7</c>, and what its query names.</summary>
public sealed record OpenableAddress(string Path)
{
    /// <summary>The names in the query that <see cref="PageReads" /> knows, all of which leave what a page reads as it is but the view.</summary>
    private static readonly string[] KNOWN = [ProjectLink.VIEW_QUERY, ProjectLink.TASK_QUERY, ProjectLink.GROUP_QUERY, PortfolioLink.FROM_QUERY];

    /// <summary>The view named; null for none.</summary>
    public string? View { get; private init; }

    /// <summary>The id of the task whose pane opens; null for none.</summary>
    public long? TaskId { get; private init; }

    /// <summary>Whether the query names something else, such as a filter, that changes what the page reads.</summary>
    public bool IsNarrowed { get; private init; }

    /// <summary>The first segment of the path with its slash, such as <c>/projects</c>.</summary>
    public string Root => $"/{Segments.FirstOrDefault()}";

    /// <summary>The id the second segment holds; null for none.</summary>
    public long? Id => IdIn(Segments.ElementAtOrDefault(1));

    /// <summary>What follows the id in the path, or the root without one; null for nothing.</summary>
    public string? Rest => string.Join('/', Segments.Skip(Id is null ? 1 : 2)) is { Length: > 0 } rest ? rest : null;

    private string[] Segments => Path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The address as <paramref name="text" /> writes it, from the first slash on.</summary>
    public static OpenableAddress From(string text)
    {
        string[] parts = text.Split('#')[0].Split('?', 2);
        NameValueCollection query = HttpUtility.ParseQueryString(parts.ElementAtOrDefault(1) ?? string.Empty);
        return new OpenableAddress(parts[0])
        {
            View = query[ProjectLink.VIEW_QUERY],
            TaskId = IdIn(query[ProjectLink.TASK_QUERY]),
            IsNarrowed = query.AllKeys.Any(name => !KNOWN.Contains(name)),
        };
    }

    private static long? IdIn(string? text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : null;
}
