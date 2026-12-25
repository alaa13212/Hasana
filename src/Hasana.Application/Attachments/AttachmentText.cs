namespace Hasana.Application.Attachments;

/// <summary>The text of a file as the Attachment viewer shows it: escaped HTML of its numbered lines or its table.</summary>
/// <param name="RichTextHtml">A Markdown file as Rich text; null for any other and for one that could not be formatted.</param>
/// <param name="Source">The text to copy; null for a table.</param>
public sealed record AttachmentText(AttachmentTextState State, string? Html = null, string? RichTextHtml = null, string? Source = null)
{
    /// <summary>A file whose text is not shown, <paramref name="state" /> saying why.</summary>
    public static AttachmentText NotShown(AttachmentTextState state) => new(state);

    /// <summary>A table, as <paramref name="html" />.</summary>
    public static AttachmentText OfTable(string html) => new(AttachmentTextState.Shown, html);

    /// <summary>The numbered lines of a plain text or code file, as <paramref name="html" />.</summary>
    public static AttachmentText OfLines(string html, string source) => new(AttachmentTextState.Shown, html, Source: source);

    /// <summary>A Markdown file, as its numbered lines and as Rich text.</summary>
    public static AttachmentText From(MarkdownFileReadout readout) => new(AttachmentTextState.Shown, readout.Html, readout.RichTextHtml, readout.Source);
}

/// <summary>A Markdown file read: the HTML of its numbered lines, its Rich text, null when it could not be formatted, and its text.</summary>
public readonly record struct MarkdownFileReadout(string Html, string? RichTextHtml, string Source);
