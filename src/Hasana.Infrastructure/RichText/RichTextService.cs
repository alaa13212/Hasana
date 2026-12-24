using System.Diagnostics;
using System.Globalization;
using System.Resources;
using Hasana.Application.Attachments;
using Hasana.Application.Portfolios;
using Hasana.Application.SignIn;
using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Highlighting;
using Markdig.Syntax;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db, IVisibility visibility, ICurrentSession session, ITextWorkshop workshop) : IRichText
{
    /// <summary>The longest part of a file without an empty line that is read as Markdown.</summary>
    private const int MAX_FILE_PART_LENGTH = 64 * 1024;

    /// <summary>How long colouring the code of all the texts of one request may take.</summary>
    private static readonly TimeSpan COLOUR_LIMIT = TimeSpan.FromSeconds(2);

    private static readonly ResourceManager STRINGS = new(typeof(MentionStrings));

    private TimeSpan _colourTimeLeft = COLOUR_LIMIT;

    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        long started = Stopwatch.GetTimestamp();
        await ColourCodeAsync(document, _colourTimeLeft, cancellationToken);
        _colourTimeLeft -= Stopwatch.GetElapsedTime(started);
        return document.ToHtml(await FindItemsAsync([document], cancellationToken));
    }

    public async Task<string?> RenderFileAsync(string markdown, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (markdown.LongestPart() > MAX_FILE_PART_LENGTH || await workshop.TryRunAsync(new TextWork<MarkdownDocument>((_, _) => markdown.ParseMarkdown(), limit), cancellationToken) is not { } document)
            return null;

        await ColourCodeAsync(document, limit, cancellationToken);
        Dictionary<MentionLink, LinkedItem> items = await FindItemsAsync([document], cancellationToken);
        return await workshop.TryRunAsync(new TextWork<string>((_, _) => document.ToHtml(items), limit), cancellationToken);
    }

    public async Task<NamedDescriptions> NameMentionsAsync(string before, string after, CancellationToken cancellationToken)
    {
        MarkdownDocument earlier = before.ParseMarkdown();
        MarkdownDocument later = after.ParseMarkdown();
        Dictionary<MentionLink, LinkedItem> items = await FindItemsAsync([earlier, later], cancellationToken);
        MentionMarks marks = MentionMarks.Avoiding(items.Values.Select(item => item.Text).Append(before).Append(after));
        MentionNames names = new(items, marks);
        return new NamedDescriptions(earlier.NameMentions(before, names), later.NameMentions(after, names), marks);
    }

    public async Task<string> NameForEditingAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        ReaderMentions mentions = await ReadReaderMentionsAsync([document], cancellationToken);
        return document.RewriteMentions(markdown, (kind, link) => mentions.TextOf(kind, link).EscapeMarkdownLinkText());
    }

    public async Task<string> NameForAgentAsync(string markdown, bool isAddressKept, CancellationToken cancellationToken)
    {
        if (isAddressKept)
            return await NameForEditingAsync(markdown, cancellationToken);

        MarkdownDocument document = markdown.ParseMarkdown();
        return document.ShowMentions(markdown, await ReadReaderMentionsAsync([document], cancellationToken));
    }

    public async Task<IReadOnlyList<string>> ExcerptAsync(IReadOnlyList<string> texts, int length, CancellationToken cancellationToken)
    {
        MarkdownDocument[] documents = texts.Select(text => text.ParseMarkdown()).ToArray();
        ReaderMentions mentions = await ReadReaderMentionsAsync(documents, cancellationToken);
        return documents.Select(document => document.PlainTextNamed(mentions.TextOf).Trim().CutTo(length)).ToList();
    }

    /// <summary>Gives the code blocks of <paramref name="document" /> their colours, or none of them when that takes longer than <paramref name="limit" />.</summary>
    private async Task ColourCodeAsync(MarkdownDocument document, TimeSpan limit, CancellationToken cancellationToken)
    {
        IReadOnlyList<FencedCodeBlock> blocks = document.ColourableCode();
        if (blocks.Count == 0 || limit <= TimeSpan.Zero)
            return;

        string[] languages = blocks.Select(block => block.Info!).Distinct().ToArray();
        TextWork<IReadOnlyList<string?>> reading = new(blocks.ReadColours, limit, languages);
        IReadOnlyList<string?>? colours = await workshop.TryRunAsync(reading, cancellationToken);
        foreach ((FencedCodeBlock block, string? html) in blocks.Zip(colours ?? []))
        {
            if (html is not null)
                ColouredCodeExtension.Colour(block, html);
        }
    }

    private async Task<ReaderMentions> ReadReaderMentionsAsync(MarkdownDocument[] documents, CancellationToken cancellationToken) =>
        new(await FindItemsAsync(documents, cancellationToken), await ReadPrivateWordsByKindAsync(cancellationToken));

    /// <summary>The words for a private item of each kind, in the reader's language.</summary>
    private async Task<Func<MentionKind, string>> ReadPrivateWordsByKindAsync(CancellationToken cancellationToken)
    {
        long readerId = session.RequirePersonId();
        Language language = await db.People.Where(person => person.Id == readerId).Select(person => person.Language).SingleAsync(cancellationToken);
        CultureInfo culture = language.CreateCulture();
        return kind => STRINGS.GetString($"Private{kind}", culture) ?? throw new InvalidOperationException($"MentionStrings has no Private{kind}.");
    }

    private async Task<Dictionary<MentionLink, LinkedItem>> FindItemsAsync(MarkdownDocument[] documents, CancellationToken cancellationToken)
    {
        IReadOnlyList<MentionLink> mentions = documents.SelectMany(document => document.Mentions()).Distinct().ToList();
        Dictionary<MentionLink, LinkedItem> items = new();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await AddNamedAsync(new MentionSource<Person>(db.People, MentionKind.Person, IdsOf(mentions, MentionKind.Person), _ => null), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Team>(db.Teams, MentionKind.Team, IdsOf(mentions, MentionKind.Team), TeamLink.PathOf), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Project>(db.Projects.Where(scope.Projects), MentionKind.Project, IdsOf(mentions, MentionKind.Project), ProjectLink.PathOf), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Portfolio>(db.Portfolios.Where(scope.Portfolios), MentionKind.Portfolio, IdsOf(mentions, MentionKind.Portfolio), PortfolioLink.PathOf), items, cancellationToken);
        await AddTasksAsync(new TaskMentions(IdsOf(mentions, MentionKind.Task), scope), items, cancellationToken);
        await AddAttachmentsAsync(new TaskMentions(documents.SelectMany(document => document.AttachmentIds()).Distinct().ToArray(), scope), items, cancellationToken);
        return items;
    }

    private static long[] IdsOf(IReadOnlyList<MentionLink> mentions, MentionKind kind) =>
        mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).ToArray();

    private static async Task AddNamedAsync<T>(MentionSource<T> source, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken) where T : class, INamed
    {
        if (source.Ids.Length == 0)
            return;

        List<Named> named = await source.Items.AsNoTracking().Where(item => source.Ids.Contains(item.Id)).Select(item => new Named(item.Id, item.Name)).ToListAsync(cancellationToken);
        foreach (Named item in named)
            items[new MentionLink(source.Kind, item.Id)] = new LinkedItem(item.Name, source.AddressOf(item.Id));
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
            items[new MentionLink(MentionKind.Task, task.Id)] = new LinkedItem($"#{task.Id} {task.Name}", task.PageProjectId is { } projectId ? ProjectLink.PathOf(projectId) : null);
    }

    private sealed record Named(long Id, string Name);

    private sealed record TaskMentions(long[] Ids, ReadScope Scope);
}
