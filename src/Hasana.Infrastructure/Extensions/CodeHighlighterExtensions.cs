using Hasana.Infrastructure.Highlighting;

namespace Hasana.Infrastructure.Extensions;

internal static class CodeHighlighterExtensions
{
    /// <summary>The inside of a code block with the colours of <paramref name="code" />; null when it has none.</summary>
    /// <exception cref="TimeoutException">Reading the code takes too long.</exception>
    public static string? ReadBlock(this ICodeHighlighters highlighters, CodeText code, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = code.Content.ToLines();
        return highlighters.Read(lines, code.Language, cancellationToken) is { } spans ? CodeMarkup.BlockOf(lines, spans) : null;
    }
}
