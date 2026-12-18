using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Search;

/// <summary>The place a search is limited to; it makes the search list tasks only.</summary>
public sealed record SearchScope(SearchScopeKind Kind, long Id)
{
    private const char SEPARATOR = ':';

    /// <summary>What <see cref="Id" /> names: a project for a project scope, a team for the others.</summary>
    public FilterValueType ValueType => Kind == SearchScopeKind.Project ? FilterValueType.Project : FilterValueType.Team;

    /// <summary>The scope as an address writes it, such as <c>project:12</c>.</summary>
    public string Write() => $"{Kind.ToString().ToLowerInvariant()}{SEPARATOR}{Id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>The scope <paramref name="text" /> names; null for none and for text that is not a scope.</summary>
    public static SearchScope? Read(string? text)
    {
        string[] parts = (text ?? string.Empty).Split(SEPARATOR);
        if (parts.Length != 2 || EnumParser.ReadDefined<SearchScopeKind>(parts[0]) is not { } kind)
            return null;

        return long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? new SearchScope(kind, id) : null;
    }
}
