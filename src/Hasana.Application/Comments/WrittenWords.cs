using Hasana.Application.Attachments;

namespace Hasana.Application.Comments;

/// <summary>A comment as its author sent it, for their page to show before Hasana answers: as Markdown, as HTML and with what goes with it.</summary>
public sealed record WrittenWords(string Markdown, string Html, DateTimeOffset At)
{
    /// <summary>The files and links that go with it.</summary>
    public IReadOnlyList<AttachmentView> Attachments { get; init; } = [];
}
