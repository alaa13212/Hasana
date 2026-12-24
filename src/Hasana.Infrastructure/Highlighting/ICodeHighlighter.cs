namespace Hasana.Infrastructure.Highlighting;

/// <summary>Finds the coloured parts of code; used by one thread at a time.</summary>
internal interface ICodeHighlighter
{
    /// <summary>Makes ready the colours of <paramref name="language" />; false when it has none.</summary>
    bool Load(string language);

    /// <summary>
    ///     The coloured parts of each of <paramref name="lines" /> of code in <paramref name="language" />; null when that has no colours or the
    ///     code is too tangled for them.
    /// </summary>
    IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken);
}
