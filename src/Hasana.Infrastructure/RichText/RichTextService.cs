using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Attachments;
using System.Diagnostics;
using System.Globalization;
using System.Resources;
using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.RichText;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Highlighting;
using Markdig.Syntax;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db, IVisibility visibility, IChangeActor actor, ICodeColours colours, ICodeHighlighters highlighters, TimeProvider clock) : IRichText
{
    /// <summary>The longest part of a file without an empty line that is read as Markdown.</summary>
    private const int MAX_FILE_PART_LENGTH = 64 * 1024;

    /// <summary>How many items and attachments a file that is formatted may link to.</summary>
    private const int MAX_FILE_LINKS = 2_000;

    /// <summary>How long all the texts of one request together may wait for the colours of their code.</summary>
    private static readonly TimeSpan COLOUR_WAIT = TimeSpan.FromMilliseconds(200);

    /// <summary>How long the texts of one request that take much work to read may take together.</summary>
    private static readonly TimeSpan SLOW_READ_LIMIT = TimeSpan.FromSeconds(3);

    private static readonly ResourceManager STRINGS = new(typeof(MentionStrings));

    private readonly SlowReadTime _slowReads = new(SLOW_READ_LIMIT, clock);
    private TimeSpan _colourWaitLeft = COLOUR_WAIT;

    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken) => (await RenderAllAsync([markdown], cancellationToken))[0];

    public async Task<IReadOnlyList<string>> RenderAllAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        MarkdownDocument[] documents = ReadText.ReadAll(texts, _slowReads, cancellationToken).Select(text => text.Document).ToArray();
        await ColourAsync(documents, cancellationToken);
        Dictionary<MentionLink, LinkedItem> items = await FindItemsAsync(LinkedItems.Of(documents), cancellationToken);
        return documents.Select(document => document.ToHtml(items, cancellationToken)).ToList();
    }

    public async Task<string> RenderForOutsideAsync(Form form, CancellationToken cancellationToken)
    {
        MarkdownDocument[] documents = ReadText.ReadAll([form.Introduction], _slowReads, cancellationToken).Select(text => text.Document).ToArray();
        await ColourAsync(documents, cancellationToken);
        long[] ids = LinkedItems.Of(documents).AttachmentIds;
        List<Attachment> pictures = ids.Length == 0 ? [] : await db.Attachments.AsNoTracking().Where(TextOwner.Form(form.Id).HasPicture).Where(picture => ids.Contains(picture.Id)).ToListAsync(cancellationToken);
        Dictionary<MentionLink, LinkedItem> shown = pictures.ToDictionary(picture => new MentionLink(MentionKind.Attachment, picture.Id),
            picture => new LinkedItem(picture.Name, PublicFormRoutes.PicturePathOf(new PublicFormPicture(form.LinkKey, picture.Id)), File: AttachmentDisplay.Image, Scan: picture.Scan));
        return documents[0].ToHtml(shown, cancellationToken);
    }

    public async Task<string?> RenderFileAsync(string markdown, FileWork work, CancellationToken cancellationToken)
    {
        if (markdown.LongestPart() > MAX_FILE_PART_LENGTH)
            return null;

        MarkdownFile? parsed = await work.TryRunAsync(stop =>
        {
            MarkdownDocument document = markdown.ParseMarkdown(ParseWork.Unlimited(stop));
            return new MarkdownFile(document, LinkedItems.Of(document));
        }, cancellationToken);
        if (parsed is not { } file || file.Document.IsReadAsPlainText() || file.Links.Count > MAX_FILE_LINKS)
            return null;

        await ColourFileAsync(file.Document, work, cancellationToken);
        if (await TryFindItemsAsync(file.Links, work.Time, cancellationToken) is not { } items)
            return null;

        return await work.TryRunAsync(stop => file.Document.ToHtml(items, stop), cancellationToken);
    }

    public async Task<NamedDescriptions> NameMentionsAsync(string before, string after, CancellationToken cancellationToken)
    {
        MarkdownDocument earlier = before.ParseMarkdown(cancellationToken);
        MarkdownDocument later = after.ParseMarkdown(cancellationToken);
        Dictionary<MentionLink, LinkedItem> items = await FindItemsAsync(LinkedItems.Of(earlier, later), cancellationToken);
        MentionMarks marks = MentionMarks.Avoiding(items.Values.Select(item => item.Text).Append(before).Append(after));
        MentionNames names = new(items, marks);
        return new NamedDescriptions(earlier.NameMentions(before, names), later.NameMentions(after, names), marks);
    }

    public async Task<string> NameForEditingAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown(cancellationToken);
        ReaderMentions mentions = await ReadReaderMentionsAsync([document], cancellationToken);
        return document.RewriteMentions(markdown, mentions.EditedTextOf);
    }

    public async Task<IReadOnlyList<string>> NameAllForAgentAsync(IReadOnlyList<string> texts, bool isAddressKept, CancellationToken cancellationToken)
    {
        ReadText[] read = ReadText.ReadAll(texts, _slowReads, cancellationToken);
        ReaderMentions mentions = await ReadReaderMentionsAsync(read.Select(text => text.Document).ToArray(), cancellationToken);
        return read.Select(NameIn).ToList();

        string NameIn(ReadText text) => text switch
        {
            { IsGivenUp: true } => text.Markdown,
            _ when isAddressKept => text.Document.RewriteMentions(text.Markdown, mentions.EditedTextOf),
            _ => text.Document.ShowMentions(text.Markdown, mentions),
        };
    }

    public async Task<IReadOnlyList<string>> ExcerptAsync(IReadOnlyList<ExcerptSource> texts, int length, CancellationToken cancellationToken)
    {
        MarkdownDocument[] documents = ReadText.ReadAll(texts.Select(text => text.Markdown).ToList(), _slowReads, cancellationToken).Select(text => text.Document).ToArray();
        ReaderMentions mentions = await ReadReaderMentionsAsync(documents, cancellationToken);
        return documents.Zip(texts, (document, text) => document.HasWordsBesides(text.OwnFileIds) ? document.PlainTextNamed(mentions.TextOf).Trim().CutTo(length) : string.Empty).ToList();
    }

    public async Task<string> ExcerptForAnybodyAsync(string text, int length, CancellationToken cancellationToken)
    {
        MarkdownDocument document = ReadText.ReadAll([text], _slowReads, cancellationToken)[0].Document;
        ReaderMentions mentions = new(await FindItemsAsync(LinkedItems.Of(document), ReadScope.ANYBODY, cancellationToken), await ReadPrivateWordsByKindAsync(cancellationToken));
        return document.PlainTextNamed(mentions.TextOf).Trim().CutTo(length);
    }

    public async Task<IReadOnlyList<ShownText>> ShowAllAsync(IReadOnlyList<string> texts, bool canEdit, CancellationToken cancellationToken)
    {
        ReadText[] read = ReadText.ReadAll(texts, _slowReads, cancellationToken);
        MarkdownDocument[] documents = read.Select(text => text.Document).ToArray();
        await ColourAsync(documents, cancellationToken);
        ReaderMentions mentions = await ReadReaderMentionsAsync(documents, cancellationToken);
        return read.Select(text => new ShownText(canEdit ? EditedOf(text, mentions) : string.Empty, text.Document.ToHtml(mentions.Items, cancellationToken))).ToList();
    }

    /// <summary>The Markdown of <paramref name="text" /> with the names in <paramref name="mentions" />, or as it is stored when it was given up.</summary>
    private static string EditedOf(ReadText text, ReaderMentions mentions) => text.IsGivenUp ? text.Markdown : text.Document.RewriteMentions(text.Markdown, mentions.EditedTextOf);

    private static List<CodeText> TextsOf(IReadOnlyList<FencedCodeBlock> blocks) => blocks.Select(block => new CodeText(block.Info!, block.Lines.ToString())).ToList();

    /// <summary>Has each of <paramref name="blocks" /> written as its HTML in <paramref name="htmls" />; one without any stays plain.</summary>
    private static void Colour(IReadOnlyList<FencedCodeBlock> blocks, IReadOnlyList<string?> htmls)
    {
        foreach ((FencedCodeBlock block, string? html) in blocks.Zip(htmls))
        {
            if (html is not null)
                ColouredCodeExtension.Colour(block, html);
        }
    }

    /// <summary>Gives the code blocks of <paramref name="documents" /> their colours, as far as those are ready in the time the request has left to wait.</summary>
    private async Task ColourAsync(MarkdownDocument[] documents, CancellationToken cancellationToken)
    {
        IReadOnlyList<FencedCodeBlock>[] blocks = documents.Select(document => document.CodeWithLanguage()).Where(found => found.Count > 0).ToArray();
        if (blocks.Length == 0)
            return;

        long started = Stopwatch.GetTimestamp();
        IReadOnlyList<IReadOnlyList<string?>> htmls = await colours.FindAsync(new CodeRequest(blocks.Select(TextsOf).ToList(), actor.PersonId, _colourWaitLeft), cancellationToken);
        for (int i = 0; i < blocks.Length; i++)
            Colour(blocks[i], htmls[i]);

        _colourWaitLeft -= Stopwatch.GetElapsedTime(started);
    }

    /// <summary>Gives the code blocks of a file their colours, or none of them when that fails or takes longer than half the time left for <paramref name="work" />, the loading of their languages not counted.</summary>
    private async Task ColourFileAsync(MarkdownDocument document, FileWork work, CancellationToken cancellationToken)
    {
        IReadOnlyList<FencedCodeBlock> blocks = document.CodeWithLanguage();
        if (blocks.Count == 0)
            return;

        List<CodeText> codes = TextsOf(blocks);
        await work.PrepareAsync(stop => highlighters.Load(codes.Select(code => code.Language).Distinct(), stop), cancellationToken);
        Colour(blocks, await work.Place.TryRunAsync(work.Time.Left / 2, stop => codes.Select(code => highlighters.ReadBlock(code, stop)).ToList(), cancellationToken) ?? []);
    }

    private async Task<ReaderMentions> ReadReaderMentionsAsync(MarkdownDocument[] documents, CancellationToken cancellationToken) =>
        new(await FindItemsAsync(LinkedItems.Of(documents), cancellationToken), await ReadPrivateWordsByKindAsync(cancellationToken));

    /// <summary>The words for a private item of each kind, in the reader's language, or in English when no person reads.</summary>
    private async Task<Func<MentionKind, string>> ReadPrivateWordsByKindAsync(CancellationToken cancellationToken)
    {
        Language language = actor.PersonId is { } readerId ? await db.People.Where(person => person.Id == readerId).Select(person => person.Language).SingleAsync(cancellationToken) : Language.ENGLISH;
        CultureInfo culture = language.CreateCulture();
        return kind => STRINGS.GetString($"Private{kind}", culture) ?? throw new InvalidOperationException($"MentionStrings has no Private{kind}.");
    }

    /// <summary>The items as <see cref="FindItemsAsync(LinkedItems, CancellationToken)" /> finds them; null when that takes longer than <paramref name="time" /> allows.</summary>
    private async Task<Dictionary<MentionLink, LinkedItem>?> TryFindItemsAsync(LinkedItems links, TimeBudget time, CancellationToken cancellationToken)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(time.Left);
        try
        {
            return await FindItemsAsync(links, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<Dictionary<MentionLink, LinkedItem>> FindItemsAsync(LinkedItems links, CancellationToken cancellationToken) =>
        await FindItemsAsync(links, await visibility.GetScopeAsync(cancellationToken), cancellationToken);

    /// <summary>The items <paramref name="links" /> name that <paramref name="scope" /> may read.</summary>
    private async Task<Dictionary<MentionLink, LinkedItem>> FindItemsAsync(LinkedItems links, ReadScope scope, CancellationToken cancellationToken)
    {
        Dictionary<MentionLink, LinkedItem> items = new();
        await AddNamedAsync(new MentionSource<Person>(db.People, MentionKind.Person, links.IdsOf(MentionKind.Person), PersonLink.PathOf), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Team>(db.Teams, MentionKind.Team, links.IdsOf(MentionKind.Team), TeamLink.PathOf), items, cancellationToken);
        await AddGoneTeamsAsync(links.IdsOf(MentionKind.Team), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Project>(db.Projects.Where(scope.Projects), MentionKind.Project, links.IdsOf(MentionKind.Project), ProjectLink.PathOf), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Portfolio>(db.Portfolios.Where(scope.Portfolios), MentionKind.Portfolio, links.IdsOf(MentionKind.Portfolio), PortfolioLink.PathOf), items, cancellationToken);
        await AddTasksAsync(new TaskMentions(links.IdsOf(MentionKind.Task), scope), items, cancellationToken);
        await AddAttachmentsAsync(new TaskMentions(links.AttachmentIds, scope), items, cancellationToken);
        return items;
    }

    private static async Task AddNamedAsync<T>(MentionSource<T> source, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken) where T : class, INamed
    {
        if (source.Ids.Length == 0)
            return;

        List<Named> named = await source.Items.AsNoTracking().Where(item => source.Ids.Contains(item.Id)).Select(item => new Named(item.Id, item.Name)).ToListAsync(cancellationToken);
        foreach (Named item in named)
            items[new MentionLink(source.Kind, item.Id)] = new LinkedItem(item.Name, source.AddressOf(item.Id));
    }

    /// <summary>Adds the names the deleted teams among <paramref name="teamIds" /> had, which lead nowhere.</summary>
    private async Task AddGoneTeamsAsync(long[] teamIds, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        long[] goneIds = teamIds.Where(id => !items.ContainsKey(new MentionLink(MentionKind.Team, id))).ToArray();
        if (goneIds.Length == 0)
            return;

        foreach (GoneTeam team in await db.GoneTeams.AsNoTracking().Where(team => goneIds.Contains(team.Id)).ToListAsync(cancellationToken))
            items[new MentionLink(MentionKind.Team, team.Id)] = new LinkedItem(team.Name, null);
    }

    private async Task AddAttachmentsAsync(TaskMentions mentions, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (mentions.Ids.Length == 0)
            return;

        List<Attachment> found = await db.ReadableAttachments(mentions.Scope).AsNoTracking().Where(attachment => mentions.Ids.Contains(attachment.Id)).ToListAsync(cancellationToken);
        foreach (Attachment attachment in found)
        {
            long? viewedId = AttachmentMedia.IsViewable(attachment.Name, attachment.Url) ? attachment.Id : null;
            items[new MentionLink(MentionKind.Attachment, attachment.Id)] = new LinkedItem(attachment.Name, attachment.Url ?? AttachmentRoutes.ContentPathOf(attachment.Id),
                File: attachment.Url is null ? AttachmentMedia.Of(attachment.Name).Display : AttachmentDisplay.Browser, Scan: attachment.Scan, ViewedId: viewedId);
        }
    }

    private async Task AddTasksAsync(TaskMentions mentions, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        foreach (TaskPage task in await db.ReadTaskPagesAsync(mentions.Scope, mentions.Ids, cancellationToken))
            items[new MentionLink(MentionKind.Task, task.Id)] = new LinkedItem($"#{task.Id} {task.Name}", task.PageProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, task.Id) : null);
    }

    /// <summary>A Markdown file and what it links to.</summary>
    private sealed record MarkdownFile(MarkdownDocument Document, LinkedItems Links);

    private sealed record Named(long Id, string Name);

    private sealed record TaskMentions(long[] Ids, ReadScope Scope);
}
