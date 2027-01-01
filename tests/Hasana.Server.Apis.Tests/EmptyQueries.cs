using System.Text.RegularExpressions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tells from the text of a query which tables must hold rows of a test for the query to have any.</summary>
/// <param name="isTableEmpty">Whether a test has no rows in the table of a name; null for a table nothing tells it of.</param>
internal sealed partial class EmptyQueries(Func<string, Func<OwnRows, bool>?> isTableEmpty)
{
    private const string SELECT = "SELECT ";
    private const string FROM = "FROM ";
    private const string WHERE = "WHERE ";
    private const string UNION = "UNION";
    private const string ALL = "ALL";
    private const string AND = "AND ";
    private const string OUTER_JOIN = "LEFT JOIN ";
    private const string LATERAL = "LATERAL ";
    private const string EXISTS_ALONE = "SELECT EXISTS (";

    /// <summary>What ends the WHERE of a query.</summary>
    public static readonly string[] QUERY_ENDS =
        ["GROUP BY", "HAVING ", "WINDOW ", "ORDER BY", "LIMIT ", "OFFSET ", "FETCH ", "FOR ", UNION, "EXCEPT", "INTERSECT", "ON CONFLICT", "RETURNING "];

    private static readonly string[] SOURCE_ENDS = [WHERE, .. QUERY_ENDS];
    private static readonly string[] JOINS = ["INNER JOIN ", "CROSS JOIN ", "JOIN ", OUTER_JOIN];
    private static readonly string[] JOINS_OR_ENDS = [.. JOINS, .. SOURCE_ENDS];

    /// <summary>Whether a query has no row for a test; null where its text does not tell.</summary>
    public Func<OwnRows, bool>? OfQuery(string query)
    {
        List<Func<OwnRows, bool>> branches = [];
        int start = 0;
        while (true)
        {
            SqlPlace next = new(query, new SqlPlace(query, start).ClauseEnd(UNION, "EXCEPT", "INTERSECT"));
            int end = next.At;
            if (end < query.Length && !next.Is(UNION) || OfSelect(query[start..end].Trim()) is not { } branch)
                return null;

            branches.Add(branch);
            if (end == query.Length)
                return branches is [var only] ? only : rows => branches.TrueForAll(isEmpty => isEmpty(rows));

            next = next.Past(UNION.Length).PastSpace();
            start = next.Is(ALL) ? next.At + ALL.Length : next.At;
        }
    }

    /// <summary>Whether the tables that <paramref name="query" /> reads, one SELECT, give it no row to count or to choose from for a test; null where its text does not tell.</summary>
    public Func<OwnRows, bool>? OfSources(string query)
    {
        int from = FromIn(query);
        if (from == query.Length || query[..from].TrimEnd().EndsWith("DISTINCT", StringComparison.Ordinal))
            return null;

        SqlPlace place = new(query, from + FROM.Length);
        SqlPlace end = place with { At = place.ClauseEnd(SOURCE_ENDS) };
        if (place.ClauseEnd("RIGHT ", "FULL ") < end.At)
            return null;

        List<Func<OwnRows, bool>> needed = [];
        AddSource(place, needed);
        for (SqlPlace join = place with { At = place.ClauseEnd(JOINS_OR_ENDS) }; join.At < end.At; join = place with { At = place.ClauseEnd(JOINS_OR_ENDS) })
        {
            string kind = JOINS.First(join.Is);
            place = join.Past(kind.Length);
            if (kind != OUTER_JOIN)
                AddSource(place, needed);
        }

        if (end.Is(WHERE))
            AddConditions(end.Past(WHERE.Length), needed);

        return needed.Count == 0 ? null : rows => needed.Exists(isEmpty => isEmpty(rows));
    }

    /// <summary>The query that <paramref name="text" /> only asks whether it has rows; null when it asks for something else.</summary>
    public static string? AskedToExist(string text)
    {
        if (!text.StartsWith(EXISTS_ALONE, StringComparison.Ordinal))
            return null;

        int close = new SqlPlace(text, EXISTS_ALONE.Length).ClauseEnd();
        return close < text.Length && OnlyName().IsMatch(text[(close + 1)..]) ? text[EXISTS_ALONE.Length..close] : null;
    }

    /// <summary>The names of the columns of <paramref name="query" />; null when it does not name each.</summary>
    public static string[]? ColumnsOf(string query)
    {
        string list = query[SELECT.Length..FromIn(query)];
        if (list.StartsWith("DISTINCT ON", StringComparison.Ordinal))
            return null;

        List<string> names = [];
        int start = 0;
        while (true)
        {
            int end = NextColumn(list, start);
            string column = list[start..end].TrimEnd();
            if (column.EndsWith('*'))
                return null;

            names.Add(LastName().Match(column).Groups["name"].Value);
            if (end == list.Length)
                return [.. names];

            start = end + 1;
        }
    }

    private Func<OwnRows, bool>? OfSelect(string query)
    {
        if (!query.StartsWith(SELECT, StringComparison.Ordinal))
            return null;

        SqlPlace from = new(query, FromIn(query));
        bool isGrouped = from.ClauseEnd("GROUP BY") < query.Length;
        return !isGrouped && (Aggregates().IsMatch(Subqueries().Replace(query[..from.At], string.Empty)) || from.ClauseEnd("HAVING ") < query.Length) ? null : OfSources(query);
    }

    /// <summary>Notes the table or query at <paramref name="place" />, which a query takes rows from.</summary>
    private void AddSource(SqlPlace place, List<Func<OwnRows, bool>> needed)
    {
        place = place.PastSpace();
        if (place.Is(LATERAL))
            place = place.Past(LATERAL.Length).PastSpace();

        Func<OwnRows, bool>? isEmpty = null;
        if (place.Is("("))
            isEmpty = OfQuery(place.Text[(place.At + 1)..place.Past(1).ClauseEnd()]);
        else if (TableName().Match(place.Text, place.At) is { Success: true } table)
            isEmpty = isTableEmpty(table.Value);

        if (isEmpty is not null)
            needed.Add(isEmpty);
    }

    /// <summary>Notes the queries that every row must be found in by the conditions at <paramref name="place" />.</summary>
    private void AddConditions(SqlPlace place, List<Func<OwnRows, bool>> needed)
    {
        int end = place.ClauseEnd(QUERY_ENDS);
        if (place.ClauseEnd("OR ") < end)
            return;

        while (place.At < end)
        {
            int next = Math.Min(place.ClauseEnd(AND), end);
            string condition = place.Text[place.At..next].Trim();
            if (FoundIn().Match(condition) is { Success: true } found && new SqlPlace(condition, found.Length).ClauseEnd() == condition.Length - 1 && OfQuery(condition[found.Length..^1]) is { } isEmpty)
                needed.Add(isEmpty);

            place = place with { At = next + AND.Length };
        }
    }

    private static int FromIn(string query) => new SqlPlace(query, SELECT.Length).ClauseEnd(FROM);

    private static int NextColumn(string list, int start)
    {
        int depth = 0;
        for (int index = start; index < list.Length; index++)
        {
            if (list[index] == '(')
                depth++;
            else if (list[index] == ')')
                depth--;
            else if (depth == 0 && list[index] == ',')
                return index;
        }

        return list.Length;
    }

    [GeneratedRegex(@"\G[a-z_][a-z_0-9]*\b(?!\s*\()")]
    private static partial Regex TableName();

    [GeneratedRegex(@"\b(?:count|sum|min|max|avg|\w+_agg|bool_or|bool_and|every|mode|percentile_\w+)\s*\(", RegexOptions.IgnoreCase)]
    private static partial Regex Aggregates();

    /// <summary>A query in parentheses, whose own rows an aggregate in it goes over.</summary>
    [GeneratedRegex(@"\(\s*SELECT\b(?>[^()]+|(?<open>\()|(?<-open>\)))*(?(open)(?!))\)")]
    private static partial Regex Subqueries();

    [GeneratedRegex(@"^(?:EXISTS \(|[\w.]+ IN \()\s*(?=SELECT\b)")]
    private static partial Regex FoundIn();

    [GeneratedRegex(@"^\s*(?:AS ""?\w+""?)?\s*$")]
    private static partial Regex OnlyName();

    [GeneratedRegex(@"(?<name>\w+)""?$")]
    private static partial Regex LastName();
}
