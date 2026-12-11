using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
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
        IReadOnlyList<HasanaLink> mentions = document.Mentions();
        Dictionary<HasanaLink, LinkedItem> items = new();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await AddPeopleAsync(IdsOf(mentions, HasanaLinkKind.Person), items, cancellationToken);
        foreach ((HasanaLink link, LinkedItem item) in await ReadTasksAsync(IdsOf(mentions, HasanaLinkKind.Task), scope, cancellationToken))
            items[link] = item;

        foreach ((HasanaLink link, LinkedItem item) in await ReadProjectsAsync(IdsOf(mentions, HasanaLinkKind.Project), scope, cancellationToken))
            items[link] = item;

        await AddTeamsAsync(IdsOf(mentions, HasanaLinkKind.Team), items, cancellationToken);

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

    private async Task AddTeamsAsync(long[] ids, Dictionary<HasanaLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<Named> teams = await db.Teams.AsNoTracking().Where(team => ids.Contains(team.Id)).Select(team => new Named(team.Id, team.Name)).ToListAsync(cancellationToken);
        foreach (Named team in teams)
            items[new HasanaLink(HasanaLinkKind.Team, team.Id)] = new LinkedItem(team.Name, TeamLink.PathOf(team.Id));
    }

    private async Task<List<(HasanaLink Link, LinkedItem Item)>> ReadTasksAsync(long[] ids, ReadScope scope, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return [];

        List<InProject> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => ids.Contains(task.Id))
            .Select(task => new InProject(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        return tasks.Select(task => (new HasanaLink(HasanaLinkKind.Task, task.Id), new LinkedItem($"#{task.Id} {task.Name}", ProjectLink.PathOf(task.ProjectId)))).ToList();
    }

    private async Task<List<(HasanaLink Link, LinkedItem Item)>> ReadProjectsAsync(long[] ids, ReadScope scope, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return [];

        List<Named> projects = await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => ids.Contains(project.Id))
            .Select(project => new Named(project.Id, project.Name)).ToListAsync(cancellationToken);
        return projects.Select(project => (new HasanaLink(HasanaLinkKind.Project, project.Id), new LinkedItem(project.Name, ProjectLink.PathOf(project.Id)))).ToList();
    }

    private sealed record InProject(long Id, string Name, long ProjectId);

    private sealed record Named(long Id, string Name);
}
