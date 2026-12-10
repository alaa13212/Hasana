using Hasana.Application.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db) : IRichText
{
    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        IReadOnlyList<HasanaLink> mentions = document.Mentions();
        Dictionary<HasanaLink, LinkedItem> items = new();
        await AddPeopleAsync(IdsOf(mentions, HasanaLinkKind.Person), items, cancellationToken);
        await AddTasksAsync(IdsOf(mentions, HasanaLinkKind.Task), items, cancellationToken);
        await AddProjectsAsync(IdsOf(mentions, HasanaLinkKind.Project), items, cancellationToken);
        return document.ToHtml(items);
    }

    private static long[] IdsOf(IReadOnlyList<HasanaLink> mentions, HasanaLinkKind kind) =>
        mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).ToArray();

    private async Task AddPeopleAsync(long[] ids, Dictionary<HasanaLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<Named> people = await db.People.AsNoTracking().Where(person => ids.Contains(person.Id)).Select(person => new Named(person.Id, person.Name)).ToListAsync(cancellationToken);
        foreach (Named person in people)
            items[new HasanaLink(HasanaLinkKind.Person, person.Id)] = new LinkedItem(person.Name, null);
    }

    private async Task AddTasksAsync(long[] ids, Dictionary<HasanaLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<InProject> tasks = await db.Tasks.AsNoTracking().Where(task => ids.Contains(task.Id)).Select(task => new InProject(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        foreach (InProject task in tasks)
            items[new HasanaLink(HasanaLinkKind.Task, task.Id)] = new LinkedItem($"#{task.Id} {task.Name}", ProjectLink.PathOf(task.ProjectId));
    }

    private async Task AddProjectsAsync(long[] ids, Dictionary<HasanaLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<Named> projects = await db.Projects.AsNoTracking().Where(project => ids.Contains(project.Id)).Select(project => new Named(project.Id, project.Name)).ToListAsync(cancellationToken);
        foreach (Named project in projects)
            items[new HasanaLink(HasanaLinkKind.Project, project.Id)] = new LinkedItem(project.Name, ProjectLink.PathOf(project.Id));
    }

    private sealed record InProject(long Id, string Name, long ProjectId);

    private sealed record Named(long Id, string Name);
}
