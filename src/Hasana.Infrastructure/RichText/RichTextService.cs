using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.RichText;

internal sealed class RichTextService(HasanaDbContext db, IVisibility visibility, ICurrentSession session) : IRichText
{
    public async Task<string> RenderAsync(string markdown, CancellationToken cancellationToken)
    {
        MarkdownDocument document = markdown.ParseMarkdown();
        IReadOnlyList<MentionLink> mentions = document.Mentions();
        Dictionary<MentionLink, LinkedItem> items = new();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await AddPeopleAsync(IdsOf(mentions, MentionKind.Person), items, cancellationToken);
        foreach ((MentionLink link, LinkedItem item) in await ReadTasksAsync(IdsOf(mentions, MentionKind.Task), scope, cancellationToken))
            items[link] = item;

        foreach ((MentionLink link, LinkedItem item) in await ReadProjectsAsync(IdsOf(mentions, MentionKind.Project), scope, cancellationToken))
            items[link] = item;

        await AddTeamsAsync(IdsOf(mentions, MentionKind.Team), items, cancellationToken);

        return document.ToHtml(items, await ReadLanguageAsync(cancellationToken));
    }

    private async Task<Language> ReadLanguageAsync(CancellationToken cancellationToken)
    {
        Language? language = await db.People.AsNoTracking().Where(person => person.Id == session.PersonId).Select(person => (Language?)person.Language).SingleOrDefaultAsync(cancellationToken);
        return language ?? Language.WORKSPACE_DEFAULT;
    }

    private static long[] IdsOf(IReadOnlyList<MentionLink> mentions, MentionKind kind) =>
        mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).ToArray();

    private async Task AddPeopleAsync(long[] ids, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<Named> people = await db.People.AsNoTracking().Where(person => ids.Contains(person.Id)).Select(person => new Named(person.Id, person.Name)).ToListAsync(cancellationToken);
        foreach (Named person in people)
            items[new MentionLink(MentionKind.Person, person.Id)] = new LinkedItem(person.Name, null);
    }

    private async Task AddTeamsAsync(long[] ids, Dictionary<MentionLink, LinkedItem> items, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return;

        List<Named> teams = await db.Teams.AsNoTracking().Where(team => ids.Contains(team.Id)).Select(team => new Named(team.Id, team.Name)).ToListAsync(cancellationToken);
        foreach (Named team in teams)
            items[new MentionLink(MentionKind.Team, team.Id)] = new LinkedItem(team.Name, TeamLink.PathOf(team.Id));
    }

    private async Task<List<(MentionLink Link, LinkedItem Item)>> ReadTasksAsync(long[] ids, ReadScope scope, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return [];

        List<InProject> tasks = await db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => ids.Contains(task.Id))
            .Select(task => new InProject(task.Id, task.Name, task.ProjectId)).ToListAsync(cancellationToken);
        return tasks.Select(task => (new MentionLink(MentionKind.Task, task.Id), new LinkedItem($"#{task.Id} {task.Name}", ProjectLink.PathOf(task.ProjectId)))).ToList();
    }

    private async Task<List<(MentionLink Link, LinkedItem Item)>> ReadProjectsAsync(long[] ids, ReadScope scope, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
            return [];

        List<Named> projects = await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => ids.Contains(project.Id))
            .Select(project => new Named(project.Id, project.Name)).ToListAsync(cancellationToken);
        return projects.Select(project => (new MentionLink(MentionKind.Project, project.Id), new LinkedItem(project.Name, ProjectLink.PathOf(project.Id)))).ToList();
    }

    private sealed record InProject(long Id, string Name, long ProjectId);

    private sealed record Named(long Id, string Name);
}
