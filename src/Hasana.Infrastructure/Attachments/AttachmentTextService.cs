using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Highlighting;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentTextService(HasanaDbContext db, IVisibility visibility, IChangeActor actor, IAttachmentStorage storage, IRichText richText, ITextWorkshop workshop, ICodeHighlighters highlighters, TimeProvider clock, ILogger<AttachmentTextService> logger) : IAttachmentTextService
{
    private const int MAX_TEXT_BYTES = 1024 * 1024;
    private const int MAX_LINES = 100_000;
    private const int MAX_TABLE_BYTES = 10 * 1024 * 1024;

    private const string MARKDOWN_LANGUAGE = "markdown";

    /// <summary>How long a table or a Markdown file may wait for a place in the workshop, which one file holds for up to 18 seconds once its languages are loaded.</summary>
    private static readonly TimeSpan PLACE_LIMIT = TimeSpan.FromSeconds(20);

    /// <summary>How long the storage may take over one file.</summary>
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(10);

    /// <summary>How long all the work on one file may take once it is read, the loading of its languages not counted.</summary>
    private static readonly TimeSpan WORK_LIMIT = TimeSpan.FromSeconds(8);

    /// <summary>A header with 1,000 rows below it, and 200,000 cells.</summary>
    private static readonly TableLimits TABLE_LIMITS = new(1_001, 200_000);

    private TextAsker Asker => new(TextPlace.File, actor.PersonId);

    public async Task<AttachmentText> GetTextAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment? found = await db.FindOpenableFileAsync(scope, attachmentId, cancellationToken);
        if (found is null || AttachmentMedia.Of(found.Name).Text is not { } kind)
            throw new RefusedException(Refusal.UnknownAttachment);

        int limit = kind == AttachmentTextKind.Table ? MAX_TABLE_BYTES : MAX_TEXT_BYTES;
        if (found.Size > limit)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (kind is AttachmentTextKind.Plain or AttachmentTextKind.Code)
            return await ShowAsync(found, text => ShowLinesAsync(new TextFile(found.Name, kind, text), cancellationToken), cancellationToken);

        using IHeldTextPlace? place = await workshop.TryTakeAsync(Asker, PLACE_LIMIT, cancellationToken);
        return place is null ? new AttachmentText(AttachmentTextState.TimedOut) : await ShowAsync(found, text => ShowHeldAsync(new HeldText(kind, text, place), cancellationToken), cancellationToken);
    }

    /// <summary>Reads <paramref name="attachment" /> and answers what <paramref name="show" /> makes of its text, or why there is none.</summary>
    private async Task<AttachmentText> ShowAsync(Attachment attachment, Func<string, Task<AttachmentText>> show, CancellationToken cancellationToken)
    {
        byte[]? bytes;
        using CancellationTokenSource limit = new(READ_LIMIT, clock);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            bytes = await storage.ReadContentAsync(attachment, stop.Token);
        }
        catch (FileNotFoundException)
        {
            throw new RefusedException(Refusal.UnknownAttachment);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Attachment text: the content of a file was not read in time. AttachmentId={AttachmentId} Limit={Limit}.", attachment.Id, READ_LIMIT);
            return new AttachmentText(AttachmentTextState.TimedOut);
        }

        if (bytes is null)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (bytes.ToText() is not { } text)
            return new AttachmentText(AttachmentTextState.Unreadable);

        return string.IsNullOrWhiteSpace(text) ? new AttachmentText(AttachmentTextState.Empty) : await show(text);
    }

    private Task<AttachmentText> ShowHeldAsync(HeldText file, CancellationToken cancellationToken)
    {
        FileWork work = new(file.Place, new TimeBudget(WORK_LIMIT));
        return file.Kind == AttachmentTextKind.Table ? ShowTableAsync(file.Text, work, cancellationToken) : ShowMarkdownAsync(file.Text, work, cancellationToken);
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

    private async Task<AttachmentText> ShowMarkdownAsync(string text, FileWork work, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = text.ToLines();
        if (lines.Count > MAX_LINES)
            return new AttachmentText(AttachmentTextState.TooLarge);

        string? richTextHtml = await richText.RenderFileAsync(text, work, cancellationToken);
        await work.PrepareAsync(stop => highlighters.Load([MARKDOWN_LANGUAGE], stop), cancellationToken);
        IReadOnlyList<IReadOnlyList<CodeSpan>>? colours = await work.TryRunAsync(stop => highlighters.Read(lines, MARKDOWN_LANGUAGE, stop), cancellationToken);
        return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedText(lines, colours), richTextHtml, text);
    }

    /// <summary>The lines of a plain text or code file, whose code has colours when a place for them comes free in time.</summary>
    private async Task<AttachmentText> ShowLinesAsync(TextFile file, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = file.Text.ToLines();
        if (lines.Count > MAX_LINES)
            return new AttachmentText(AttachmentTextState.TooLarge);

        if (file.Kind == AttachmentTextKind.Plain)
            return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedText(lines), Source: file.Text);

        string language = Path.GetExtension(file.Name);
        TextWork<IReadOnlyList<IReadOnlyList<CodeSpan>>> reading = new(Asker, WORK_LIMIT, stop => highlighters.Read(lines, language, stop))
        {
            Prepare = stop => highlighters.Load([language], stop),
        };
        return new AttachmentText(AttachmentTextState.Shown, CodeMarkup.NumberedCode(lines, await workshop.TryRunAsync(reading, cancellationToken)), Source: file.Text);
    }

    /// <summary>The text of a table or a Markdown file and the place in the workshop it is worked through in.</summary>
    private sealed record HeldText(AttachmentTextKind Kind, string Text, IHeldTextPlace Place);

    private readonly record struct TextFile(string Name, AttachmentTextKind Kind, string Text);
}
