using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Highlighting;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentTextService(HasanaDbContext db, IVisibility visibility, IChangeActor actor, IAttachmentStorage storage, IRichText richText, ITextWorkshop workshop, ICodeHighlighters highlighters, ILogger<AttachmentTextService> logger) : IAttachmentTextService
{
    private const int MAX_TEXT_BYTES = 1024 * 1024;
    private const int MAX_LINES = 100_000;
    private const int MAX_TABLE_BYTES = 10 * 1024 * 1024;

    private const string MARKDOWN_LANGUAGE = "markdown";

    /// <summary>How long a file may wait for a place in the workshop and be read there, together.</summary>
    private static readonly TimeSpan OPEN_LIMIT = TimeSpan.FromSeconds(10);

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

        TimeBudget opening = new(OPEN_LIMIT);
        using IHeldTextPlace? place = await workshop.TryTakeAsync(new TextAsker(TextPlace.File, actor.PersonId), opening.Left, cancellationToken);
        return place is null ? new AttachmentText(AttachmentTextState.TimedOut) : await ShowAsync(new HeldFile(found, kind, place), opening, cancellationToken);
    }

    private async Task<AttachmentText> ShowAsync(HeldFile file, TimeBudget opening, CancellationToken cancellationToken)
    {
        byte[]? bytes;
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(opening.Left);
        try
        {
            bytes = await ReadAsync(file.Attachment, time.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Attachment text: the content of a file was not read in time. AttachmentId={AttachmentId} Limit={Limit}.", file.Attachment.Id, OPEN_LIMIT);
            return new AttachmentText(AttachmentTextState.TimedOut);
        }

        if (bytes is null)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (bytes.ToText() is not { } text)
            return new AttachmentText(AttachmentTextState.Unreadable);

        if (string.IsNullOrWhiteSpace(text))
            return new AttachmentText(AttachmentTextState.Empty);

        FileWork work = new(file.Place, new TimeBudget(WORK_LIMIT));
        return file.Kind == AttachmentTextKind.Table ? await ShowTableAsync(text, work, cancellationToken) : await ShowLinesAsync(new TextFile(file.Attachment.Name, file.Kind, text), work, cancellationToken);
    }

    /// <summary>The content of <paramref name="attachment" />; null when it is over the size recorded for it.</summary>
    private async Task<byte[]?> ReadAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        await using Stream content = await storage.OpenAsync(attachment.StorageKey!, cancellationToken).WaitAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownAttachment);
        return await content.ReadWithinAsync((int)attachment.Size, cancellationToken);
    }

    private static async Task<AttachmentText> ShowTableAsync(string text, FileWork work, CancellationToken cancellationToken) =>
        await work.TryRunAsync(stop => ShowTable(text, stop), cancellationToken)
        ?? new AttachmentText(AttachmentTextState.TimedOut);

    private static AttachmentText ShowTable(string text, CancellationToken cancellationToken)
    {
        if (SeparatedValues.Read(text, TABLE_LIMITS, cancellationToken) is not { } rows)
            return new AttachmentText(AttachmentTextState.TooLarge);

        return rows.Count == 0 ? new AttachmentText(AttachmentTextState.Empty) : new AttachmentText(AttachmentTextState.Shown, TableMarkup.Of(rows, cancellationToken));
    }

    private async Task<AttachmentText> ShowLinesAsync(TextFile file, FileWork work, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = file.Text.ToLines();
        if (lines.Count > MAX_LINES)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (file.Kind == AttachmentTextKind.Plain)
            return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedText(lines), Source: file.Text);

        bool isMarkdown = file.Kind == AttachmentTextKind.Markdown;
        string language = isMarkdown ? MARKDOWN_LANGUAGE : Path.GetExtension(file.Name);
        string? richTextHtml = isMarkdown ? await richText.RenderFileAsync(file.Text, work, cancellationToken) : null;
        IReadOnlyList<IReadOnlyList<CodeSpan>>? colours = await work.TryRunAsync(stop => highlighters.Read(lines, language, stop), cancellationToken);
        return new AttachmentText(AttachmentTextState.Shown, isMarkdown ? CodeMarkup.NumberedText(lines, colours) : CodeMarkup.NumberedCode(lines, colours), richTextHtml, file.Text);
    }

    /// <summary>A file and the place in the workshop it is read and worked through in.</summary>
    private sealed record HeldFile(Attachment Attachment, AttachmentTextKind Kind, IHeldTextPlace Place);

    private readonly record struct TextFile(string Name, AttachmentTextKind Kind, string Text);
}
