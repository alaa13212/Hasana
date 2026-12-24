namespace Hasana.Application.Attachments;

/// <summary>The text of a file as the Attachment viewer shows it: escaped HTML of its numbered lines or its table.</summary>
/// <param name="FormattedHtml">A Markdown file as Rich text; null for any other and for one that could not be formatted.</param>
/// <param name="Source">The text to copy; null for a table.</param>
public sealed record AttachmentText(AttachmentTextState State, string? Html = null, string? FormattedHtml = null, string? Source = null);
