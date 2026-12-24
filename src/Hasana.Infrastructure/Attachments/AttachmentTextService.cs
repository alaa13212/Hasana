using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Highlighting;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentTextService(HasanaDbContext db, IVisibility visibility, IAttachmentStorage storage, IRichText richText, ITextWorkshop workshop, ICodeHighlighters highlighters) : IAttachmentTextService
{
    private const int MAX_TEXT_BYTES = 1024 * 1024;
    private const int MAX_LINES = 100_000;
    private const int MAX_TABLE_BYTES = 10 * 1024 * 1024;

    private const string MARKDOWN_LANGUAGE = "markdown";

    /// <summary>How long all the work on one file may take once it is read.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(8);

    /// <summary>A header with 1,000 rows below it, and 200,000 cells.</summary>
    private static readonly TableLimits TABLE_LIMITS = new(1_001, 200_000);

    public async Task<AttachmentText> GetTextAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment? found = await db.FindOpenableFileAsync(scope, attachmentId, cancellationToken);
        if (found is null || AttachmentMedia.Of(found.Name).Text is not { } kind)
            throw new RefusedException(Refusal.UnknownAttachment);

        int limit = kind == AttachmentTextKind.Table ? MAX_TABLE_BYTES : MAX_TEXT_BYTES;
        if (found.Size > limit)
            return new AttachmentText(AttachmentTextState.TooLarge);

        await using Stream content = await storage.OpenAsync(found.StorageKey!, cancellationToken) ?? throw new RefusedException(Refusal.UnknownAttachment);
        if (await content.ReadWithinAsync(limit, cancellationToken) is not { } bytes)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (bytes.ToText() is not { } text)
            return new AttachmentText(AttachmentTextState.Unreadable);

        if (string.IsNullOrWhiteSpace(text))
            return new AttachmentText(AttachmentTextState.Empty);

        return kind == AttachmentTextKind.Table ? await ShowTableAsync(text, cancellationToken) : await ShowLinesAsync(new TextFile(found.Name, kind, text), cancellationToken);
    }

    private async Task<AttachmentText> ShowTableAsync(string text, CancellationToken cancellationToken) =>
        await workshop.TryRunAsync(new TextWork<AttachmentText>(TextPlace.File, WORK_LIMIT, stop => ShowTable(text, stop)), cancellationToken)
        ?? new AttachmentText(AttachmentTextState.TimedOut);

    private static AttachmentText ShowTable(string text, CancellationToken cancellationToken)
    {
        if (SeparatedValues.Read(text, TABLE_LIMITS, cancellationToken) is not { } rows)
            return new AttachmentText(AttachmentTextState.TooLarge);

        return rows.Count == 0 ? new AttachmentText(AttachmentTextState.Empty) : new AttachmentText(AttachmentTextState.Shown, TableMarkup.Of(rows, cancellationToken));
    }

    private async Task<AttachmentText> ShowLinesAsync(TextFile file, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = file.Text.ToLines();
        if (lines.Count > MAX_LINES)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (file.Kind == AttachmentTextKind.Plain)
            return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedText(lines), Source: file.Text);

        bool isMarkdown = file.Kind == AttachmentTextKind.Markdown;
        string language = isMarkdown ? MARKDOWN_LANGUAGE : Path.GetExtension(file.Name);
        TimeBudget time = new(WORK_LIMIT);
        string? richTextHtml = isMarkdown ? await richText.RenderFileAsync(file.Text, time, cancellationToken) : null;
        TextWork<IReadOnlyList<IReadOnlyList<CodeSpan>>> reading = new(TextPlace.File, time.Left, stop => highlighters.Read(lines, language, stop));
        IReadOnlyList<IReadOnlyList<CodeSpan>>? colours = await workshop.TryRunAsync(reading, cancellationToken);
        return new AttachmentText(AttachmentTextState.Shown, isMarkdown ? CodeMarkup.NumberedText(lines, colours) : CodeMarkup.NumberedCode(lines, colours), richTextHtml, file.Text);
    }

    private readonly record struct TextFile(string Name, AttachmentTextKind Kind, string Text);
}
