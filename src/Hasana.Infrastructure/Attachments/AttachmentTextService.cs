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
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentTextService(HasanaDbContext db, IVisibility visibility, IAttachmentStorage storage, IRichText richText, ITextWorkshop workshop) : IAttachmentTextService
{
    private const int MAX_TEXT_BYTES = 1024 * 1024;
    private const int MAX_LINES = 100_000;
    private const int MAX_TABLE_BYTES = 10 * 1024 * 1024;

    /// <summary>How many rows a table may have below its header.</summary>
    private const int MAX_ROWS = 1_000;

    private const int MAX_CELLS = 200_000;
    private const string MARKDOWN_LANGUAGE = "markdown";

    /// <summary>How long colouring or formatting one file may take.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(4);

    public async Task<AttachmentText> GetTextAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment? found = await db.ReadableAttachments(scope).AsNoTracking()
            .SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.StorageKey != null && attachment.Scan == ScanState.Ready, cancellationToken);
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

        return kind == AttachmentTextKind.Table ? ShowTable(text) : await ShowLinesAsync(new TextFile(found.Name, kind, text), cancellationToken);
    }

    private static AttachmentText ShowTable(string text)
    {
        IReadOnlyList<IReadOnlyList<string>> rows = SeparatedValues.Read(text, MAX_ROWS + 2);
        if (rows.Count == 0)
            return new AttachmentText(AttachmentTextState.Empty);

        int width = rows.Max(row => row.Count);
        return rows.Count > MAX_ROWS + 1 || (long)width * rows.Count > MAX_CELLS
            ? new AttachmentText(AttachmentTextState.TooLarge)
            : new AttachmentText(AttachmentTextState.Shown, TableMarkup.Of(rows, width));
    }

    private async Task<AttachmentText> ShowLinesAsync(TextFile file, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = CodeMarkup.LinesOf(file.Text);
        if (lines.Count > MAX_LINES)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (file.Kind == AttachmentTextKind.Plain)
            return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedText(lines), Source: file.Text);

        bool isMarkdown = file.Kind == AttachmentTextKind.Markdown;
        string language = isMarkdown ? MARKDOWN_LANGUAGE : Path.GetExtension(file.Name);
        TextWork<IReadOnlyList<IReadOnlyList<CodeSpan>>> reading = new((highlighter, stop) => highlighter.Read(lines, language, stop), WORK_LIMIT, language);
        IReadOnlyList<IReadOnlyList<CodeSpan>>? colours = await workshop.TryRunAsync(reading, cancellationToken);
        string? formatted = isMarkdown ? await richText.RenderFileAsync(file.Text, WORK_LIMIT, cancellationToken) : null;
        return new AttachmentText(AttachmentTextState.Shown, isMarkdown ? CodeMarkup.NumberedText(lines, colours) : CodeMarkup.NumberedCode(lines, colours), formatted, file.Text);
    }

    private readonly record struct TextFile(string Name, AttachmentTextKind Kind, string Text);
}
