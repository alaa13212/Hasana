using Hasana.Domain.Localisation;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for the direction of text.</summary>
public static class TextDirectionExtensions
{
    private const char ISOLATE_START = '\u2068';
    private const char ISOLATE_END = '\u2069';

    /// <summary>The HTML <c>dir</c> value of <paramref name="direction" />.</summary>
    public static string ToHtmlDirection(this TextDirection direction) => direction.ToString().ToLowerInvariant();

    /// <summary>
    ///     <paramref name="name" /> between the Unicode isolates, for plain text shown to a person, where it keeps its own direction and leaves the
    ///     words around it alone; empty when there is no name.
    /// </summary>
    public static string Isolated(this string? name) => string.IsNullOrEmpty(name) ? string.Empty : $"{ISOLATE_START}{name}{ISOLATE_END}";
}
