namespace Hasana.Infrastructure.Highlighting;

/// <summary>The colour of each TextMate scope.</summary>
internal static class ScopeColours
{
    /// <summary>The scopes that settle a colour, a narrower one before the wider one it is part of; one without a colour settles that there is none.</summary>
    private static readonly (string Scope, CodeColour? Colour)[] KNOWN =
    [
        ("comment", CodeColour.Comment),
        ("punctuation.definition.comment", CodeColour.Comment),
        ("string", CodeColour.Text),
        ("punctuation.definition.string", CodeColour.Text),
        ("constant.language", CodeColour.Keyword),
        ("constant", CodeColour.Number),
        ("keyword.operator.new", CodeColour.Keyword),
        ("keyword.operator.expression", CodeColour.Keyword),
        ("keyword.operator.word", CodeColour.Keyword),
        ("keyword.operator", null),
        ("keyword", CodeColour.Keyword),
        ("storage", CodeColour.Keyword),
        ("variable.language", CodeColour.Keyword),
        ("variable", null),
        ("entity.name.function", CodeColour.Function),
        ("support.function", CodeColour.Function),
        ("entity.name.tag", CodeColour.Tag),
        ("entity.name.section", CodeColour.Heading),
        ("entity.name.variable", null),
        ("entity.name", CodeColour.Type),
        ("entity.other.attribute-name", CodeColour.Attribute),
        ("support.type.property-name", CodeColour.Attribute),
        ("support.type", CodeColour.Type),
        ("support.class", CodeColour.Type),
        ("markup.heading", CodeColour.Heading),
        ("markup.inserted", CodeColour.Added),
        ("markup.deleted", CodeColour.Removed),
        ("meta.interpolation", null),
        ("meta.embedded", null),
        ("meta.template.expression", null),
    ];

    /// <summary>The colour of a part within <paramref name="scopes" />, the outermost first; null when it has none.</summary>
    public static CodeColour? Of(IReadOnlyList<string> scopes)
    {
        for (int i = scopes.Count - 1; i >= 0; i--)
        {
            string scope = scopes[i];
            foreach ((string known, CodeColour? colour) in KNOWN)
            {
                if (scope.StartsWith(known, StringComparison.Ordinal) && (scope.Length == known.Length || scope[known.Length] == '.'))
                    return colour;
            }
        }

        return null;
    }
}
