namespace Hasana.Infrastructure.RichText;

/// <summary>Turns stored rich text into what a page shows. A text that takes too much work to read, or for which a page with many has no time left, shows as plain text.</summary>
internal interface IRichText
{
    /// <summary>The HTML of <paramref name="markdown" />, with every <c>hasana:</c> link showing the current name of its item.</summary>
    Task<string> RenderAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>The HTML of <paramref name="markdown" /> for someone without an account, who reads every item and attachment it links to as private.</summary>
    Task<string> RenderForOutsideAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>The HTML of each of <paramref name="texts" /> as <see cref="RenderAsync" /> answers it.</summary>
    Task<IReadOnlyList<string>> RenderAllAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);

    /// <summary>
    ///     The HTML of a Markdown file as <see cref="RenderAsync" /> writes it; null when it is too tangled, links to too many items or is not
    ///     ready within the time of <paramref name="work" />.
    /// </summary>
    Task<string?> RenderFileAsync(string markdown, FileWork work, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="before" /> and <paramref name="after" /> as written, with every <c>hasana:</c> link replaced by the current name of
    ///     its item, or by the <see cref="MentionMarks" /> of its kind when the reader may not read it or it no longer exists.
    /// </summary>
    Task<NamedDescriptions> NameMentionsAsync(string before, string after, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="markdown" /> as the reader edits it: every <c>hasana:</c> link holds the current name of its item, or its
    ///     private words in the reader's language.
    /// </summary>
    Task<string> NameForEditingAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>
    ///     Each of <paramref name="texts" /> as a page shows it: as <see cref="NameForEditingAsync" /> answers, empty unless <paramref name="canEdit" />, and as
    ///     <see cref="RenderAsync" /> answers. The Markdown of one there was no time to read holds no names.
    /// </summary>
    Task<IReadOnlyList<ShownText>> ShowAllAsync(IReadOnlyList<string> texts, bool canEdit, CancellationToken cancellationToken);

    /// <summary>
    ///     The start of each of <paramref name="texts" /> in plain words, at most <paramref name="length" /> characters, with every
    ///     <c>hasana:</c> link reading as for <see cref="NameForEditingAsync" />.
    /// </summary>
    Task<IReadOnlyList<string>> ExcerptAsync(IReadOnlyList<ExcerptSource> texts, int length, CancellationToken cancellationToken);

    /// <summary>The start of <paramref name="text" /> as <see cref="ExcerptAsync" /> answers it, with every item that not everyone in the workspace may read as private.</summary>
    Task<string> ExcerptForAnybodyAsync(string text, int length, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="markdown" /> as an agent reads it: every <c>hasana:</c> link holds the current name of its item. A link to an item the
    ///     reader may not read or that is gone reads as the private words of its kind, with its address kept when <paramref name="isAddressKept" />.
    /// </summary>
    Task<string> NameForAgentAsync(string markdown, bool isAddressKept, CancellationToken cancellationToken);

    /// <summary>Each of <paramref name="texts" /> as <see cref="NameForAgentAsync" /> answers it with no address kept; one there was no time to read stays as it is stored.</summary>
    Task<IReadOnlyList<string>> NameAllForAgentAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}
