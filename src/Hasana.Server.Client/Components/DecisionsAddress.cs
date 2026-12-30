using System.Collections.Specialized;
using System.Web;
using Hasana.Application.Decisions;
using Hasana.Application.Search;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>How the address of a project's Decisions tab writes what the list is narrowed to.</summary>
public static class DecisionsAddress
{
    /// <summary>The query name that holds the words searched for.</summary>
    public const string TEXT_QUERY = "text";

    /// <summary>The query name that holds the id of each person picked as who decided.</summary>
    public const string DECIDER_QUERY = "decider";

    /// <summary>The query name that holds where the Decisions come from.</summary>
    public const string ORIGIN_QUERY = "origin";

    private static readonly IReadOnlyList<string> NAMES = [TEXT_QUERY, DECIDER_QUERY, ORIGIN_QUERY];

    /// <summary>The query parameters that narrow the list as <paramref name="query" /> does, a null or empty one taking its parameter out.</summary>
    public static Dictionary<string, object?> Write(ProjectDecisionsQuery query) => new()
    {
        [TEXT_QUERY] = query.Text.Length == 0 ? null : query.Text,
        [DECIDER_QUERY] = query.DeciderIds.Select(personId => personId.ToInvariantString()).ToArray(),
        [ORIGIN_QUERY] = query.Origin?.ToString(),
    };

    /// <summary>What <paramref name="address" /> narrows the list to; what it names wrongly is left out.</summary>
    public static ProjectDecisionsQuery Read(Uri address)
    {
        NameValueCollection values = HttpUtility.ParseQueryString(address.Query);
        string text = values[TEXT_QUERY] ?? string.Empty;
        return new ProjectDecisionsQuery
        {
            Text = text.Length > SearchForm.MAX_TEXT_LENGTH ? text[..SearchForm.MAX_TEXT_LENGTH] : text,
            DeciderIds = (values.GetValues(DECIDER_QUERY) ?? []).Select(key => long.TryParse(key, out long personId) ? personId : (long?)null).OfType<long>().Distinct().ToList(),
            Origin = Enum.TryParse(values[ORIGIN_QUERY], out DecisionOrigin origin) && Enum.IsDefined(origin) ? origin : null,
        };
    }

    /// <summary>Whether two queries narrow the list alike.</summary>
    public static bool IsAlike(ProjectDecisionsQuery query, ProjectDecisionsQuery other) =>
        query.Text == other.Text && query.Origin == other.Origin && query.DeciderIds.SequenceEqual(other.DeciderIds);

    /// <summary>Whether <paramref name="target" /> is the page at <paramref name="address" /> with the list narrowed otherwise.</summary>
    public static bool IsSamePage(Uri address, Uri target) => WithoutNarrowing(address) == WithoutNarrowing(target);

    private static string WithoutNarrowing(Uri address)
    {
        NameValueCollection values = HttpUtility.ParseQueryString(address.Query);
        foreach (string name in NAMES)
            values.Remove(name);

        return $"{address.GetLeftPart(UriPartial.Path)}?{values}";
    }
}
