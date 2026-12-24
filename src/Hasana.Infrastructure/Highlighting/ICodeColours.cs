namespace Hasana.Infrastructure.Highlighting;

/// <summary>The colours of the code blocks of Rich text, kept from one read to the next.</summary>
internal interface ICodeColours
{
    /// <summary>
    ///     The HTML of each of <paramref name="codes" /> with its colours; null for one without any and for one whose colours are not ready within
    ///     <paramref name="wait" />. The colours of the last are made ready for a later read.
    /// </summary>
    Task<IReadOnlyList<string?>> FindAsync(IReadOnlyList<CodeText> codes, TimeSpan wait, CancellationToken cancellationToken);
}
