using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Search;

internal sealed class SearchService(HasanaDbContext db, IVisibility visibility) : ISearchService
{
    public async Task<SearchResults> SearchAsync(SearchForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(form.Text);
        if (terms.Count == 0)
            return SearchResults.Empty;

        SearchRequest request = new(await visibility.GetScopeAsync(cancellationToken), terms, form.Kind is null ? SearchForm.PREVIEW_COUNT : SearchForm.MAX_COUNT);
        return new SearchResults(
            form.Kind is null or SearchKind.Task ? await FindTasksAsync(request, cancellationToken) : SearchGroup<TaskResult>.Empty,
            form.Kind is null or SearchKind.Project ? await FindProjectsAsync(request, cancellationToken) : SearchGroup<ProjectSummary>.Empty,
            form.Kind is null or SearchKind.Team ? await FindTeamsAsync(request, cancellationToken) : SearchGroup<TeamSummary>.Empty,
            form.Kind is null or SearchKind.Person ? await FindPeopleAsync(request, cancellationToken) : SearchGroup<PersonSummary>.Empty);
    }

    private async Task<SearchGroup<TaskResult>> FindTasksAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> found = new TaskSearch(db).Find(request.Scope, request.Terms);
        int total = await found.CountAsync(cancellationToken);
        List<TaskItem> tasks = await found.AsNoTracking().Take(request.Take).ToListAsync(cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(request.Scope, tasks.Select(task => task.Id).ToArray(), cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        long[] projectIds = pages.Values.OfType<long>().Distinct().ToArray();
        Dictionary<long, string> projectNames = await db.Projects.AsNoTracking().Where(project => projectIds.Contains(project.Id)).ToDictionaryAsync(project => project.Id, project => project.Name, cancellationToken);
        return new SearchGroup<TaskResult>(tasks.Select(task => HitOf(task, pages.GetValueOrDefault(task.Id) is { } id ? new Place(id, projectNames[id]) : null)).ToList(), total);
    }

    private static TaskResult HitOf(TaskItem task, Place? place) => new(task.Id, task.Name, task.Status, place?.ProjectId, place?.ProjectName);

    private async Task<SearchGroup<ProjectSummary>> FindProjectsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<Project> found = request.Terms.Aggregate(db.Projects.Where(request.Scope.Projects), (projects, term) => projects.Matching(project => project.SearchText, term));
        int total = await found.CountAsync(cancellationToken);
        List<ProjectSummary> projects = await found.AsNoTracking().OrderBy(project => project.Name).ThenBy(project => project.Id).Take(request.Take)
            .Select(project => new ProjectSummary(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, false)).ToListAsync(cancellationToken);
        return new SearchGroup<ProjectSummary>(projects, total);
    }

    private async Task<SearchGroup<TeamSummary>> FindTeamsAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<Team> found = request.Terms.Aggregate(db.Teams.AsQueryable(), (teams, term) => teams.Matching(team => team.SearchText, term));
        int total = await found.CountAsync(cancellationToken);
        List<Team> teams = await found.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).Take(request.Take).ToListAsync(cancellationToken);
        return new SearchGroup<TeamSummary>(teams.Select(TeamSummary.From).ToList(), total);
    }

    private async Task<SearchGroup<PersonSummary>> FindPeopleAsync(SearchRequest request, CancellationToken cancellationToken)
    {
        IQueryable<Person> found = request.Terms.Aggregate(db.People.Where(person => person.DeactivatedAt == null), (people, term) => people.Matching(person => person.SearchText, term));
        int total = await found.CountAsync(cancellationToken);
        List<Person> people = await found.AsNoTracking().OrderBy(person => person.Name).ThenBy(person => person.Id).Take(request.Take).ToListAsync(cancellationToken);
        return new SearchGroup<PersonSummary>(people.Select(PersonSummary.From).ToList(), total);
    }

    private sealed record Place(long ProjectId, string ProjectName);
}
