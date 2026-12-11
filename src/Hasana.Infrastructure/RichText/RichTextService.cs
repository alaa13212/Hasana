using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db, IVisibility visibility) : IRichText
{
    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        IReadOnlyList<MentionLink> mentions = document.Mentions();
        Dictionary<MentionLink, LinkedItem> items = new();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await AddNamedAsync(new MentionSource<Person>(db.People, MentionKind.Person, IdsOf(mentions, MentionKind.Person), _ => null), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Team>(db.Teams, MentionKind.Team, IdsOf(mentions, MentionKind.Team), TeamLink.PathOf), items, cancellationToken);
        await AddNamedAsync(new MentionSource<Project>(db.Projects.Where(scope.Projects), MentionKind.Project, IdsOf(mentions, MentionKind.Project), ProjectLink.PathOf), items, cancellationToken);
        await AddTasksAsync(new TaskMentions(IdsOf(mentions, MentionKind.Task), scope), items, cancellationToken);

        return document.ToHtml(items);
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

    private async Task AddTasksAsync(TaskMentions mentions, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        ReadScope scope = mentions.Scope;
        long[] ids = mentions.Ids;
        if (ids.Length == 0)
            return;

        List<InProject> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => ids.Contains(task.Id))
            .Select(task => new InProject(task.Id, task.Name, task.ProjectId, task.ParentId ?? task.Id)).ToListAsync(cancellationToken);
        long[] listed = tasks.Select(task => task.ListedId).Distinct().ToArray();
        ILookup<long, long> readable = (await (
                from home in db.TaskHomes.AsNoTracking().Where(item => listed.Contains(item.TaskId))
                join project in db.Projects.AsNoTracking().Where(scope.Projects) on home.ProjectId equals project.Id
                select new { home.TaskId, home.ProjectId })
            .ToListAsync(cancellationToken)).ToLookup(home => home.TaskId, home => home.ProjectId);
        foreach (InProject task in tasks)
            items[new MentionLink(MentionKind.Task, task.Id)] = new LinkedItem($"#{task.Id} {task.Name}", AddressOf(task, readable[task.ListedId].ToList()));
    }

    /// <summary>The page of the task's owning project when the reader may read it, else of the readable project that lists it with the lowest id, else none.</summary>
    private static string? AddressOf(InProject task, List<long> readableProjectIds)
    {
        if (readableProjectIds.Count == 0)
            return null;

        return ProjectLink.PathOf(readableProjectIds.Contains(task.ProjectId) ? task.ProjectId : readableProjectIds.Min());
    }

    private sealed record InProject(long Id, string Name, long ProjectId, long ListedId);

    private sealed record Named(long Id, string Name);

    private sealed record TaskMentions(long[] Ids, ReadScope Scope);
}
