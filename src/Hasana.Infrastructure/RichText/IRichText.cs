namespace Hasana.Infrastructure.RichText;

/// <summary>Turns stored rich text into what a page shows.</summary>
internal interface IRichText
{
    /// <summary>The HTML of <paramref name="markdown" />, with every <c>hasana:</c> link showing the current name of its item.</summary>
    Task<string> RenderAsync(string markdown, CancellationToken cancellationToken);

    /// <summary>
    ///     <paramref name="before" /> and <paramref name="after" /> as written, with every <c>hasana:</c> link replaced by the current name of
    ///     its item, or by the <see cref="MentionMarks" /> of its kind when the reader may not read it or it no longer exists.
    /// </summary>
    Task<NamedDescriptions> NameMentionsAsync(string before, string after, CancellationToken cancellationToken);
}
