using System.Globalization;
using System.Resources;
using Hasana.Application.Attachments;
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
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db, IVisibility visibility, ICurrentSession session) : IRichText
{
    private static readonly ResourceManager STRINGS = new(typeof(MentionStrings));

    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        return document.ToHtml(await FindItemsAsync([document], cancellationToken));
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
        Func<MentionKind, LinkInline, string> textOf = await ReadTextsAsync([document], cancellationToken);
        return document.RewriteMentions(markdown, (kind, link) => textOf(kind, link).EscapeMarkdownLinkText());
    }

    public async Task<IReadOnlyList<string>> ExcerptAsync(IReadOnlyList<string> texts, int length, CancellationToken cancellationToken)
    {
        MarkdownDocument[] documents = texts.Select(text => text.ParseMarkdown()).ToArray();
        Func<MentionKind, LinkInline, string> textOf = await ReadTextsAsync(documents, cancellationToken);
        return documents.Select(document => document.PlainTextNamed(textOf).Trim().CutTo(length)).ToList();
    }

    /// <summary>
    ///     What the brackets of each Hasana link in <paramref name="documents" /> hold for the reader: the item's current name, as
    ///     <see cref="MentionLink.TextFor" /> writes a person's, or the private words of its kind in their language.
    /// </summary>
    private async Task<Func<MentionKind, LinkInline, string>> ReadTextsAsync(MarkdownDocument[] documents, CancellationToken cancellationToken)
    {
        Dictionary<MentionLink, LinkedItem> items = await FindItemsAsync(documents, cancellationToken);
        Func<MentionKind, string> privateWords = await ReadPrivateWordsAsync(cancellationToken);
        return (kind, link) =>
        {
            LinkedItem item = link.ItemOf(kind, items);
            if (item.PrivateKind is not null || !MentionLink.TryParse(link.Url, out MentionLink target))
                return privateWords(kind);

            return kind == MentionKind.Person ? target.TextFor(item.Text) : item.Text;
        };
    }

    /// <summary>The words for a private item of each kind, in the reader's language.</summary>
    private async Task<Func<MentionKind, string>> ReadPrivateWordsAsync(CancellationToken cancellationToken)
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
            items[new MentionLink(MentionKind.Attachment, attachment.Id)] = new LinkedItem(attachment.Name, attachment.Url ?? AttachmentRoutes.ContentPathOf(attachment.Id),
                File: attachment.Url is null ? AttachmentMedia.Of(attachment.Name).Display : AttachmentDisplay.Browser, Scan: attachment.Scan);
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
