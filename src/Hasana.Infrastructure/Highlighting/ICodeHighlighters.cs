namespace Hasana.Infrastructure.Highlighting;

/// <summary>The highlighters of the server, shared by all threads.</summary>
internal interface ICodeHighlighters
{
    /// <summary>Loads each of <paramref name="languages" /> that has colours, for the reads that follow.</summary>
    void Load(IEnumerable<string> languages, CancellationToken cancellationToken);

    /// <summary>The coloured parts of each of <paramref name="lines" /> as <see cref="ICodeHighlighter.Read" /> finds them.</summary>
    /// <exception cref="TimeoutException">Reading them takes too long, the loading of the language not counted.</exception>
    IReadOnlyList<IReadOnlyList<CodeSpan>>? Read(IReadOnlyList<string> lines, string language, CancellationToken cancellationToken);
}
