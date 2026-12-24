namespace Hasana.Infrastructure.Highlighting;

/// <summary>The colours of the code blocks of Rich text, kept from one read to the next.</summary>
internal interface ICodeColours
{
    /// <summary>
    ///     The HTML with its colours of each block of each of the texts of <paramref name="request" />; null for one without any, for one past
    ///     as many as one text gets colours for, and for one whose colours are not ready within the wait. The colours of the last are made ready for a later read.
    /// </summary>
    Task<IReadOnlyList<IReadOnlyList<string?>>> FindAsync(CodeRequest request, CancellationToken cancellationToken);
}
